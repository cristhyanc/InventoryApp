using Inventory.Application.Feedback.Public;
using Inventory.Application.Time;
using Inventory.Domain.Feedback;
using Inventory.Domain.Machines;
using Xunit;

namespace Inventory.UnitTests.Application.Feedback;

/// <summary>
/// The order of the anonymous submission use case (issue #1425): validate, then throttle, then the
/// honeypot, then the store - and one audit event per outcome, carrying no content. The limits count
/// new rows: a retry of a stored submission is accepted even when no slot is free, and gives back a
/// slot it took.
/// </summary>
public class PublicFeedbackTests
{
    private static readonly DateTime Now = new(2026, 12, 17, 1, 0, 0, DateTimeKind.Utc);

    private static readonly PublicFeedbackThrottleDecision Refused = new(false, TimeSpan.FromMinutes(7));

    private readonly FakeStore _store = new();
    private readonly FakeThrottle _throttle = new();
    private readonly FakeAudit _audit = new();

    private PublicFeedback UseCase() => new(_store, _throttle, _audit, new FixedClock());

    private static PublicFeedbackSubmission Submission(
        string? token = "a-token", Guid? requestId = null, string? honeypot = null, string? message = "Hello") =>
        new(token, requestId ?? Guid.NewGuid(), honeypot, new CustomerFeedbackDraft("General", message, null, null, null, null), "203.0.113.9");

    [Fact]
    public async Task An_invalid_submission_is_refused_before_the_throttle_or_the_store()
    {
        var result = await UseCase().SubmitAsync(Submission(message: ""), CancellationToken.None);

        Assert.Equal(PublicFeedbackSubmissionOutcome.Invalid, result.Outcome);
        Assert.Equal(0, _throttle.Calls);
        Assert.Empty(_store.Submitted);
        Assert.Equal(PublicFeedbackAuditOutcome.Invalid, Assert.Single(_audit.Entries).Outcome);
    }

    [Fact]
    public async Task A_missing_request_id_is_invalid()
    {
        var submission = Submission() with { ClientRequestId = null };

        var result = await UseCase().SubmitAsync(submission, CancellationToken.None);

        Assert.Equal((PublicFeedbackSubmissionOutcome.Invalid, CustomerFeedbackPolicy.RequestIdRefusal), (result.Outcome, result.Refusal));
    }

    [Fact]
    public async Task A_throttled_honeypot_hit_is_refused_and_never_reaches_the_store()
    {
        _throttle.Decision = Refused;

        var result = await UseCase().SubmitAsync(Submission(honeypot: "x"), CancellationToken.None);

        Assert.Equal((PublicFeedbackSubmissionOutcome.Throttled, (TimeSpan?)TimeSpan.FromMinutes(7)), (result.Outcome, result.RetryAfter));
        Assert.Empty(_store.Submitted);
        Assert.Empty(_throttle.Released);
        Assert.Equal(PublicFeedbackAuditOutcome.Throttled, Assert.Single(_audit.Entries).Outcome);
    }

    [Fact]
    public async Task A_throttled_submission_asks_the_store_not_to_admit_a_new_row_and_is_refused_when_it_would_be_one()
    {
        _throttle.Decision = Refused;
        _store.Result = new PublicFeedbackStoreResult(PublicFeedbackStoreOutcome.NotAdmitted, 4, 9);

        var result = await UseCase().SubmitAsync(Submission(), CancellationToken.None);

        Assert.Equal((PublicFeedbackSubmissionOutcome.Throttled, (TimeSpan?)TimeSpan.FromMinutes(7)), (result.Outcome, result.RetryAfter));
        Assert.False(Assert.Single(_store.Submitted).AdmitNew);
        Assert.Empty(_throttle.Released);
        Assert.Equal(
            new PublicFeedbackAuditEntry(4, 9, CustomerFeedbackCategory.General, PublicFeedbackAuditOutcome.Throttled, Now),
            Assert.Single(_audit.Entries));
    }

    [Fact]
    public async Task A_throttled_retry_of_a_stored_submission_is_accepted()
    {
        _throttle.Decision = Refused;
        _store.Result = new PublicFeedbackStoreResult(PublicFeedbackStoreOutcome.AlreadyStored, 4, 9);

        var result = await UseCase().SubmitAsync(Submission(), CancellationToken.None);

        Assert.Equal(PublicFeedbackSubmissionOutcome.Accepted, result.Outcome);
        Assert.False(Assert.Single(_store.Submitted).AdmitNew);
        Assert.Empty(_throttle.Released);
        Assert.Equal(
            new PublicFeedbackAuditEntry(4, 9, CustomerFeedbackCategory.General, PublicFeedbackAuditOutcome.Replayed, Now),
            Assert.Single(_audit.Entries));
    }

    [Fact]
    public async Task A_throttled_attempt_with_an_unavailable_token_is_answered_as_throttled()
    {
        _throttle.Decision = Refused;
        _store.Result = new PublicFeedbackStoreResult(PublicFeedbackStoreOutcome.Unavailable, null, null);

        var result = await UseCase().SubmitAsync(Submission(), CancellationToken.None);

        Assert.Equal(PublicFeedbackSubmissionOutcome.Throttled, result.Outcome);
        Assert.Equal(PublicFeedbackAuditOutcome.Throttled, Assert.Single(_audit.Entries).Outcome);
    }

    [Fact]
    public async Task An_allowed_retry_of_a_stored_submission_gives_its_slot_back()
    {
        _store.Result = new PublicFeedbackStoreResult(PublicFeedbackStoreOutcome.AlreadyStored, 4, 9);

        var result = await UseCase().SubmitAsync(Submission(), CancellationToken.None);

        Assert.Equal(PublicFeedbackSubmissionOutcome.Accepted, result.Outcome);
        Assert.True(Assert.Single(_store.Submitted).AdmitNew);
        var (token, client, decision) = Assert.Single(_throttle.Released);
        Assert.Equal((MachineFeedbackLinkPolicy.HashToken("a-token"), "203.0.113.9", _throttle.Decision), (token, client, decision));
    }

    [Theory]
    [InlineData(PublicFeedbackStoreOutcome.Stored)]
    [InlineData(PublicFeedbackStoreOutcome.Unavailable)]
    public async Task A_new_row_or_an_unavailable_token_keeps_its_slot(PublicFeedbackStoreOutcome stored)
    {
        _store.Result = new PublicFeedbackStoreResult(stored, null, null);

        await UseCase().SubmitAsync(Submission(), CancellationToken.None);

        Assert.Empty(_throttle.Released);
    }

    [Fact]
    public async Task A_honeypot_hit_is_accepted_and_never_stored()
    {
        var result = await UseCase().SubmitAsync(Submission(honeypot: "https://spam"), CancellationToken.None);

        Assert.Equal(PublicFeedbackSubmissionOutcome.Accepted, result.Outcome);
        Assert.Empty(_store.Submitted);
        Assert.Empty(_throttle.Released);
        Assert.Equal(PublicFeedbackAuditOutcome.Honeypot, Assert.Single(_audit.Entries).Outcome);
    }

    [Fact]
    public async Task A_stored_submission_is_hashed_timestamped_and_audited_with_the_links_ids()
    {
        var requestId = Guid.NewGuid();
        _store.Result = new PublicFeedbackStoreResult(PublicFeedbackStoreOutcome.Stored, 4, 9);

        var result = await UseCase().SubmitAsync(Submission(requestId: requestId), CancellationToken.None);

        Assert.Equal(PublicFeedbackSubmissionOutcome.Accepted, result.Outcome);
        var (hash, record, admitNew) = Assert.Single(_store.Submitted);
        Assert.Equal(MachineFeedbackLinkPolicy.HashToken("a-token"), hash);
        Assert.True(admitNew);
        Assert.Equal((requestId, Now, "Hello"), (record.ClientRequestId, record.ReceivedAtUtc, record.Feedback.Message));
        Assert.Equal(MachineFeedbackLinkPolicy.HashToken("a-token"), _throttle.LastTokenKey);
        Assert.Equal(
            new PublicFeedbackAuditEntry(4, 9, CustomerFeedbackCategory.General, PublicFeedbackAuditOutcome.Stored, Now),
            Assert.Single(_audit.Entries));
    }

    [Theory]
    [InlineData(PublicFeedbackStoreOutcome.AlreadyStored, PublicFeedbackSubmissionOutcome.Accepted, PublicFeedbackAuditOutcome.Replayed)]
    [InlineData(PublicFeedbackStoreOutcome.Unavailable, PublicFeedbackSubmissionOutcome.Unavailable, PublicFeedbackAuditOutcome.Unavailable)]
    public async Task The_store_outcome_decides_the_answer(
        PublicFeedbackStoreOutcome stored, PublicFeedbackSubmissionOutcome expected, PublicFeedbackAuditOutcome audited)
    {
        _store.Result = new PublicFeedbackStoreResult(stored, null, null);

        var result = await UseCase().SubmitAsync(Submission(), CancellationToken.None);

        Assert.Equal(expected, result.Outcome);
        Assert.Equal(audited, Assert.Single(_audit.Entries).Outcome);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public async Task A_blank_token_is_unavailable_without_reading_anything(string? token)
    {
        Assert.Null(await UseCase().LookupAsync(token, CancellationToken.None));
        Assert.Equal(
            PublicFeedbackSubmissionOutcome.Unavailable,
            (await UseCase().SubmitAsync(Submission(token: token), CancellationToken.None)).Outcome);
        Assert.Equal(0, _store.Lookups);
        Assert.Empty(_store.Submitted);
    }

    [Fact]
    public async Task A_lookup_asks_the_store_by_the_tokens_hash()
    {
        _store.Label = "Gym foyer";

        Assert.Equal("Gym foyer", await UseCase().LookupAsync("a-token", CancellationToken.None));
        Assert.Equal(MachineFeedbackLinkPolicy.HashToken("a-token"), _store.LastLookupHash);
    }

    private sealed class FixedClock : IClock
    {
        public DateTime UtcNow => Now;
    }

    private sealed class FakeStore : IPublicFeedbackStore
    {
        public string? Label { get; set; }

        public PublicFeedbackStoreResult Result { get; set; } = new(PublicFeedbackStoreOutcome.Stored, 1, 1);

        public List<(string Hash, PublicFeedbackRecord Record, bool AdmitNew)> Submitted { get; } = [];

        public int Lookups { get; private set; }

        public string? LastLookupHash { get; private set; }

        public Task<string?> FindPublicLabelAsync(string tokenHash, CancellationToken cancellationToken)
        {
            Lookups++;
            LastLookupHash = tokenHash;
            return Task.FromResult(Label);
        }

        public Task<PublicFeedbackStoreResult> SubmitAsync(
            string tokenHash, PublicFeedbackRecord record, bool admitNew, CancellationToken cancellationToken)
        {
            Submitted.Add((tokenHash, record, admitNew));
            return Task.FromResult(Result);
        }
    }

    private sealed class FakeThrottle : IPublicFeedbackThrottle
    {
        public PublicFeedbackThrottleDecision Decision { get; set; } = new(true, TimeSpan.Zero, Now);

        public List<(string Token, string Client, PublicFeedbackThrottleDecision Decision)> Released { get; } = [];

        public int Calls { get; private set; }

        public string? LastTokenKey { get; private set; }

        public PublicFeedbackThrottleDecision TryAcquire(string tokenHash, string clientAddressKey)
        {
            Calls++;
            LastTokenKey = tokenHash;
            return Decision;
        }

        public void Release(string tokenHash, string clientAddressKey, PublicFeedbackThrottleDecision decision) =>
            Released.Add((tokenHash, clientAddressKey, decision));
    }

    private sealed class FakeAudit : IPublicFeedbackAudit
    {
        public List<PublicFeedbackAuditEntry> Entries { get; } = [];

        public void Record(PublicFeedbackAuditEntry entry) => Entries.Add(entry);
    }
}
