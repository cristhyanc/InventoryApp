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
    private readonly IPublicFeedbackAudit _audit;
    private readonly IClock _clock;

    public PublicFeedback(
        IPublicFeedbackStore store,
        IPublicFeedbackThrottle throttle,
        IPublicFeedbackAudit audit,
        IClock clock)
    {
        _store = store;
        _throttle = throttle;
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
    /// <para><strong>Retries and the limits.</strong> The limits count new rows, not requests. A
    /// retry of a submission already stored (same link, same request id) is answered with the
    /// original 202 whether or not a slot is free, and if it took one it gives it back. That needs no
    /// read of feedback rows: the store makes the same insert, the unique index refuses it, and when
    /// no slot was free an insert that <em>would</em> have been new is rolled back and answered 429.
    /// An unavailable token still spends its slot, and while the limits are spent it is answered 429
    /// like any other refused attempt, so a throttled caller learns nothing about the link.</para>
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

        var throttle = _throttle.TryAcquire(tokenHash, submission.ClientAddressKey);

        // A form field no person sees: anything in it was filled in by a script. The script gets the
        // ordinary answer and nothing is written, so it learns nothing from the difference. It is
        // never stored, so it can never be a retry: it keeps its slot, and is refused like any other
        // attempt once the limits are spent.
        if (!string.IsNullOrEmpty(submission.Honeypot))
        {
            if (!throttle.Allowed)
            {
                return Throttled(null, null, feedback.Category, throttle);
            }

            Audit(null, null, feedback.Category, PublicFeedbackAuditOutcome.Honeypot);
            return PublicFeedbackSubmissionResult.Accepted;
        }

        var stored = await _store.SubmitAsync(
            tokenHash,
            new PublicFeedbackRecord(requestId, feedback, _clock.UtcNow),
            admitNew: throttle.Allowed,
            cancellationToken);

        switch (stored.Outcome)
        {
            case PublicFeedbackStoreOutcome.Stored:
                Audit(stored.LinkId, stored.BusinessId, feedback.Category, PublicFeedbackAuditOutcome.Stored);
                return PublicFeedbackSubmissionResult.Accepted;

            case PublicFeedbackStoreOutcome.AlreadyStored:
                // Nothing new was written, so the retry does not keep the slot it took.
                if (throttle.Allowed)
                {
                    _throttle.Release(tokenHash, submission.ClientAddressKey, throttle);
                }

                Audit(stored.LinkId, stored.BusinessId, feedback.Category, PublicFeedbackAuditOutcome.Replayed);
                return PublicFeedbackSubmissionResult.Accepted;

            case PublicFeedbackStoreOutcome.NotAdmitted:
                return Throttled(stored.LinkId, stored.BusinessId, feedback.Category, throttle);

            default:
                if (!throttle.Allowed)
                {
                    return Throttled(null, null, feedback.Category, throttle);
                }

                Audit(null, null, feedback.Category, PublicFeedbackAuditOutcome.Unavailable);
                return PublicFeedbackSubmissionResult.Unavailable;
        }
    }

    private PublicFeedbackSubmissionResult Throttled(
        int? linkId, int? businessId, CustomerFeedbackCategory category, PublicFeedbackThrottleDecision throttle)
    {
        Audit(linkId, businessId, category, PublicFeedbackAuditOutcome.Throttled);
        return PublicFeedbackSubmissionResult.Throttled(throttle.RetryAfter);
    }

    private static string? HashOf(string? token) =>
        string.IsNullOrWhiteSpace(token) || token.Length > MaxTokenLength
            ? null
            : MachineFeedbackLinkPolicy.HashToken(token);

    private void Audit(
        int? linkId, int? businessId, CustomerFeedbackCategory? category, PublicFeedbackAuditOutcome outcome) =>
        _audit.Record(new PublicFeedbackAuditEntry(linkId, businessId, category, outcome, _clock.UtcNow));
}
