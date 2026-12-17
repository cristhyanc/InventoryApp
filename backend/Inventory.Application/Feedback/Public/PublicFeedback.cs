using Inventory.Application.Time;
using Inventory.Domain.Feedback;
using Inventory.Domain.Machines;

namespace Inventory.Application.Feedback.Public;

/// <summary>
/// The two anonymous customer feedback use cases (issue #1425): look up which machine a sticker's
/// link is for, and send feedback about it. They run under a <em>denied</em> business scope - the
/// caller is a member of the public - and the business is never something the request names: it is
/// read off the link row the token identifies, inside the store's own transaction.
/// </summary>
public sealed class PublicFeedback
{
    /// <summary>
    /// Longer than any token the link policy issues by a wide margin. A value past it is answered as
    /// unavailable without hashing or reading anything; every other value is hashed and looked up, so
    /// an unknown token, a disabled one and a retired one take the same path.
    /// </summary>
    private const int MaxTokenLength = 128;

    private readonly IPublicFeedbackStore _store;
    private readonly IPublicFeedbackThrottle _throttle;
    private readonly IPublicFeedbackReplayMemory _replays;
    private readonly IPublicFeedbackAudit _audit;
    private readonly IClock _clock;

    public PublicFeedback(
        IPublicFeedbackStore store,
        IPublicFeedbackThrottle throttle,
        IPublicFeedbackReplayMemory replays,
        IPublicFeedbackAudit audit,
        IClock clock)
    {
        _store = store;
        _throttle = throttle;
        _replays = replays;
        _audit = audit;
        _clock = clock;
    }

    /// <summary>The usable link's public label, or <c>null</c> for every unavailable case alike.</summary>
    public Task<string?> LookupAsync(string? token, CancellationToken cancellationToken) =>
        HashOf(token) is { } tokenHash
            ? _store.FindPublicLabelAsync(tokenHash, cancellationToken)
            : Task.FromResult<string?>(null);

    /// <summary>
    /// Validates, throttles, drops a honeypot hit silently, and otherwise stores the submission.
    /// One audit event is recorded for every outcome.
    ///
    /// <para><strong>Retries, the limits and database work.</strong> The limits count new rows, not
    /// requests, and every call to the store needs a free slot, so the database work this route can
    /// cause is bounded by the limits. A retry of a submission this process accepted in the last
    /// <see cref="CustomerFeedbackPolicy.ReplayWindow"/> is answered with its original <c>202</c>
    /// from <see cref="IPublicFeedbackReplayMemory"/> before the throttle, with no slot and no
    /// database work. A retry this process does not remember (stored before a restart) takes a slot,
    /// is recognised by the store's unique index, gives the slot back and is remembered from then on.
    /// Anything the throttle refuses is <c>429</c> without reaching the database, so a throttled
    /// caller learns nothing about links. The one gap: after a restart, a retry of a pre-restart
    /// submission is <c>429</c> while its limits are spent again; with a free slot it is the original
    /// <c>202</c> as always.</para>
    /// </summary>
    public async Task<PublicFeedbackSubmissionResult> SubmitAsync(
        PublicFeedbackSubmission submission, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(submission);

        var validation = CustomerFeedbackPolicy.Validate(submission.Draft);
        if (!validation.IsValid || submission.ClientRequestId is not { } requestId || requestId == Guid.Empty)
        {
            Audit(null, null, null, PublicFeedbackAuditOutcome.Invalid);
            return PublicFeedbackSubmissionResult.Invalid(validation.Refusal ?? CustomerFeedbackPolicy.RequestIdRefusal);
        }

        var feedback = validation.Feedback!;

        if (HashOf(submission.Token) is not { } tokenHash)
        {
            Audit(null, null, feedback.Category, PublicFeedbackAuditOutcome.Unavailable);
            return PublicFeedbackSubmissionResult.Unavailable;
        }

        // A retry this process accepted is answered from memory: no slot, no database work, however
        // often it is repeated and whether or not the limits are spent.
        if (_replays.Find(tokenHash, requestId) is { } accepted)
        {
            Audit(accepted.LinkId, accepted.BusinessId, feedback.Category, PublicFeedbackAuditOutcome.Replayed);
            return PublicFeedbackSubmissionResult.Accepted;
        }

        // Anything else the throttle refuses - a new request id, the same id for another link, an
        // unavailable token, a honeypot hit - is 429 without reaching the database.
        var throttle = _throttle.TryAcquire(tokenHash, submission.ClientAddressKey);
        if (!throttle.Allowed)
        {
            Audit(null, null, feedback.Category, PublicFeedbackAuditOutcome.Throttled);
            return PublicFeedbackSubmissionResult.Throttled(throttle.RetryAfter);
        }

        // A form field no person sees: anything in it was filled in by a script. The script gets the
        // ordinary answer and nothing is written, so it learns nothing from the difference.
        if (!string.IsNullOrEmpty(submission.Honeypot))
        {
            Audit(null, null, feedback.Category, PublicFeedbackAuditOutcome.Honeypot);
            return PublicFeedbackSubmissionResult.Accepted;
        }

        var stored = await _store.SubmitAsync(
            tokenHash,
            new PublicFeedbackRecord(requestId, feedback, _clock.UtcNow),
            cancellationToken);

        switch (stored.Outcome)
        {
            case PublicFeedbackStoreOutcome.Stored:
                Remember(tokenHash, requestId, stored);
                Audit(stored.LinkId, stored.BusinessId, feedback.Category, PublicFeedbackAuditOutcome.Stored);
                return PublicFeedbackSubmissionResult.Accepted;

            case PublicFeedbackStoreOutcome.AlreadyStored:
                // A retry of a row this process does not remember (stored before a restart). Nothing
                // new was written, so it does not keep the slot it took, and from now on it is
                // answered from memory like any other retry.
                _throttle.Release(tokenHash, submission.ClientAddressKey, throttle);
                Remember(tokenHash, requestId, stored);
                Audit(stored.LinkId, stored.BusinessId, feedback.Category, PublicFeedbackAuditOutcome.Replayed);
                return PublicFeedbackSubmissionResult.Accepted;

            default:
                Audit(null, null, feedback.Category, PublicFeedbackAuditOutcome.Unavailable);
                return PublicFeedbackSubmissionResult.Unavailable;
        }
    }

    private void Remember(string tokenHash, Guid requestId, PublicFeedbackStoreResult stored)
    {
        if (stored is { LinkId: { } linkId, BusinessId: { } businessId })
        {
            _replays.Remember(tokenHash, requestId, new PublicFeedbackAcceptedSubmission(linkId, businessId));
        }
    }

    private static string? HashOf(string? token) =>
        string.IsNullOrWhiteSpace(token) || token.Length > MaxTokenLength
            ? null
            : MachineFeedbackLinkPolicy.HashToken(token);

    private void Audit(
        int? linkId, int? businessId, CustomerFeedbackCategory? category, PublicFeedbackAuditOutcome outcome) =>
        _audit.Record(new PublicFeedbackAuditEntry(linkId, businessId, category, outcome, _clock.UtcNow));
}
