using Inventory.Domain.Feedback;

namespace Inventory.Application.Feedback.Public;

/// <summary>
/// One anonymous submission as the public route received it (issue #1425). <see cref="Token"/> is
/// the feedback link's token from the JSON body; <see cref="ClientAddressKey"/> is the client
/// address the transport resolved (after the trusted forwarded-header rules), used only as an
/// in-memory throttle key and never stored or logged.
/// </summary>
public sealed record PublicFeedbackSubmission(
    string? Token,
    Guid? ClientRequestId,
    string? Honeypot,
    CustomerFeedbackDraft Draft,
    string ClientAddressKey);

/// <summary>How a public submission was answered.</summary>
public enum PublicFeedbackSubmissionOutcome
{
    /// <summary><c>202</c>: stored, replayed, or silently dropped by the honeypot - the sender cannot tell which.</summary>
    Accepted,

    /// <summary><c>400</c> with one fixed refusal sentence.</summary>
    Invalid,

    /// <summary><c>404</c>: the token names no usable link. The same answer for every reason.</summary>
    Unavailable,

    /// <summary><c>429</c> with <c>Retry-After</c>.</summary>
    Throttled,
}

/// <summary>The answer to a public submission.</summary>
public sealed record PublicFeedbackSubmissionResult(
    PublicFeedbackSubmissionOutcome Outcome,
    string? Refusal,
    TimeSpan? RetryAfter)
{
    public static PublicFeedbackSubmissionResult Accepted { get; } = new(PublicFeedbackSubmissionOutcome.Accepted, null, null);

    public static PublicFeedbackSubmissionResult Unavailable { get; } = new(PublicFeedbackSubmissionOutcome.Unavailable, null, null);

    public static PublicFeedbackSubmissionResult Invalid(string refusal) =>
        new(PublicFeedbackSubmissionOutcome.Invalid, refusal, null);

    public static PublicFeedbackSubmissionResult Throttled(TimeSpan retryAfter) =>
        new(PublicFeedbackSubmissionOutcome.Throttled, null, retryAfter);
}

/// <summary>A validated submission ready for the store, with the instant it was received.</summary>
public sealed record PublicFeedbackRecord(
    Guid ClientRequestId,
    ValidCustomerFeedback Feedback,
    DateTime ReceivedAtUtc);

/// <summary>What the store did with a submission.</summary>
public enum PublicFeedbackStoreOutcome
{
    /// <summary>A new row was written.</summary>
    Stored,

    /// <summary>A row with the same link and request id already existed; nothing was written.</summary>
    AlreadyStored,

    /// <summary>The token names no usable link; nothing was written.</summary>
    Unavailable,
}

/// <summary>
/// The store's answer. <see cref="LinkId"/> and <see cref="BusinessId"/> are the ids the link row
/// carried, for the audit event only; they never reach the response.
/// </summary>
public sealed record PublicFeedbackStoreResult(
    PublicFeedbackStoreOutcome Outcome,
    int? LinkId,
    int? BusinessId);

/// <summary>
/// The persistence port of the two public feedback routes (issue #1425). Both methods find the link
/// by the token's hash through the one reviewed, business-pinned read, and only a usable link
/// (enabled, not retired, its machine active and its business <c>Active</c>) answers at all.
/// </summary>
public interface IPublicFeedbackStore
{
    /// <summary>The usable link's public label, or <c>null</c> for every unavailable case alike.</summary>
    Task<string?> FindPublicLabelAsync(string tokenHash, CancellationToken cancellationToken);

    /// <summary>
    /// Inside one write transaction: reads the link, and only if it is usable inserts the feedback
    /// row with the business and machine taken from that link row. A second submission with the same
    /// request id for the same link writes nothing and answers <see cref="PublicFeedbackStoreOutcome.AlreadyStored"/>.
    /// The store is only called with a free throttle slot, so every call is bounded by the limits.
    /// </summary>
    Task<PublicFeedbackStoreResult> SubmitAsync(
        string tokenHash, PublicFeedbackRecord record, CancellationToken cancellationToken);
}

/// <summary>
/// The throttle's decision for one submission. An allowed decision carries the instant its slot was
/// recorded at, so <see cref="IPublicFeedbackThrottle.Release"/> can give back exactly that slot.
/// </summary>
public sealed record PublicFeedbackThrottleDecision(bool Allowed, TimeSpan RetryAfter, DateTime? AcquiredAtUtc = null)
{
    public static PublicFeedbackThrottleDecision Allow { get; } = new(true, TimeSpan.Zero);
}

/// <summary>
/// The in-memory abuse limits of the submission route (issue #1425): per link token, per client
/// address and one ceiling for the whole instance, each over a rolling hour. A submission is counted
/// against all three only when all three allow it. A slot is only kept by a submission that wrote a
/// new row: a retry of one already stored gives its slot back.
/// </summary>
public interface IPublicFeedbackThrottle
{
    PublicFeedbackThrottleDecision TryAcquire(string tokenHash, string clientAddressKey);

    /// <summary>
    /// Gives back the slot an allowed <paramref name="decision"/> took from all three windows. A
    /// refused decision, or one whose slot has already left the window, changes nothing.
    /// </summary>
    void Release(string tokenHash, string clientAddressKey, PublicFeedbackThrottleDecision decision);
}

/// <summary>A submission this process stored or saw replayed: which link and business it belongs to.</summary>
public sealed record PublicFeedbackAcceptedSubmission(int LinkId, int BusinessId);

/// <summary>
/// The in-memory record of submissions this process has accepted (issue #1425): which (token hash,
/// request id) pairs were stored or recognised as retries in the last
/// <see cref="Inventory.Domain.Feedback.CustomerFeedbackPolicy.ReplayWindow"/>. It lets a retry be
/// answered with its original <c>202</c> while the limits are spent <em>without touching the
/// database</em>, so an attempt the throttle refuses never takes the write lock. It is process
/// memory, not a read of feedback rows: it holds only what this process itself wrote or confirmed,
/// and a restart forgets it, like the throttle's counters.
/// </summary>
public interface IPublicFeedbackReplayMemory
{
    /// <summary>The accepted submission for this pair, or <c>null</c> when this process has none in the window.</summary>
    PublicFeedbackAcceptedSubmission? Find(string tokenHash, Guid clientRequestId);

    /// <summary>Records that this pair was stored or recognised as a retry of a stored row.</summary>
    void Remember(string tokenHash, Guid clientRequestId, PublicFeedbackAcceptedSubmission submission);
}

/// <summary>What happened to one public submission, for the audit trail.</summary>
public enum PublicFeedbackAuditOutcome
{
    Stored,

    Replayed,

    Honeypot,

    Invalid,

    Unavailable,

    Throttled,
}

/// <summary>
/// One audit event of the public submission route. Deliberately has no field for the token, the
/// message, the product name, the selection code, the reply email or the client address, so none of
/// them can reach the trail by a sink's discretion.
/// </summary>
public sealed record PublicFeedbackAuditEntry(
    int? LinkId,
    int? BusinessId,
    CustomerFeedbackCategory? Category,
    PublicFeedbackAuditOutcome Outcome,
    DateTime OccurredAtUtc);

/// <summary>The audit trail of the public submission route.</summary>
public interface IPublicFeedbackAudit
{
    void Record(PublicFeedbackAuditEntry entry);
}
