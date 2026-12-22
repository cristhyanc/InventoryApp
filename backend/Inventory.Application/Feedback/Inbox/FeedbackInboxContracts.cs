using Inventory.Domain.Feedback;
using Inventory.Domain.Tenancy;

namespace Inventory.Application.Feedback.Inbox;

/// <summary>
/// What the operator's feedback inbox is asked for (issue #1413), exactly as the request carried it:
/// the filter values are still the caller's own text, because an unknown one is refused rather than
/// ignored (<see cref="FeedbackInbox"/> parses them through
/// <see cref="CustomerFeedbackInboxPolicy"/>).
///
/// <para><see cref="From"/>/<see cref="To"/> are inclusive <em>business</em> dates in the business's
/// own time zone, not instants: <see cref="FeedbackInbox"/> converts them to the UTC boundaries of
/// those business days through <see cref="Time.IBusinessCalendar"/>, so a caller never has to know
/// the zone or its daylight-saving transitions. Any time component is ignored.</para>
///
/// <para><see cref="Page"/>/<see cref="PageSize"/> are what the caller asked for;
/// <see cref="CustomerFeedbackInboxPolicy.ResolvePaging"/> decides what it gets, and
/// <see cref="CustomerFeedbackInboxPolicy.ResolveSkip"/> turns the pair into an offset in 64 bits,
/// so a page number far beyond the end is an empty page rather than an offset that wrapped back into
/// feedback the caller has already read.</para>
/// </summary>
public sealed record FeedbackInboxQuery(
    long? MachineId = null,
    string? Category = null,
    string? Status = null,
    DateTime? From = null,
    DateTime? To = null,
    bool? Urgent = null,
    int? Page = null,
    int? PageSize = null);

/// <summary>
/// The resolved query the persistence port is given: the filter values have become the declared
/// vocabulary, the business days have become UTC instants over <c>ReceivedAtUtc</c> and the
/// requested page has become a bounded <see cref="Skip"/>/<see cref="Take"/>.
///
/// <para>The store applies these predicates and nothing else - it never decides a window or a bound,
/// and it never adds a business predicate, because tenant ownership is enforced centrally
/// (AGENTS.md § Tenant ownership and data isolation).</para>
///
/// <para><see cref="ReceivedFromUtc"/> is an inclusive lower boundary and
/// <see cref="ReceivedBeforeUtc"/> an exclusive upper one; <c>null</c> leaves that side open - which
/// a range reaching the last date a calendar can represent legitimately is.
/// <see cref="Skip"/> is already bounded by <see cref="CustomerFeedbackInboxPolicy.MaxSkip"/>, so
/// the adapter never has to decide what an impossible offset means.
/// <see cref="UrgentOnly"/> narrows to <see cref="CustomerFeedbackInboxPolicy.UrgentCategories"/>
/// and combines with <see cref="Category"/> rather than replacing it.</para>
/// </summary>
public sealed record FeedbackInboxFilter(
    long? MachineId,
    CustomerFeedbackCategory? Category,
    CustomerFeedbackStatus? Status,
    DateTime? ReceivedFromUtc,
    DateTime? ReceivedBeforeUtc,
    bool UrgentOnly,
    int Skip,
    int Take);

/// <summary>
/// One feedback item as the inbox list shows it. <see cref="SiteName"/> is filled in by
/// <see cref="FeedbackInbox"/> from the one fleet read, and is <c>null</c> for a business with no
/// working Nayax connection, for a machine no provider names, and whenever the fleet read fails.
/// </summary>
public sealed record FeedbackInboxItem(
    long Id,
    DateTime ReceivedAtUtc,
    long MachineId,
    string MachineName,
    string? SiteName,
    CustomerFeedbackCategory Category,
    bool IsUrgent,
    CustomerFeedbackStatus Status,
    int? Rating,
    string Message,
    int Revision,
    DateTime? ResolvedAtUtc,
    DateTime? StatusChangedAtUtc,
    int NoteCount);

/// <summary>What the store answers: the rows of the requested slice, and how many the filter matches.</summary>
public sealed record FeedbackInboxResult(IReadOnlyList<FeedbackInboxItem> Items, int TotalCount);

/// <summary>
/// One bounded page of the inbox, newest first. <see cref="Page"/>/<see cref="PageSize"/> are the
/// resolved values the caller actually received, which may differ from what it requested.
/// </summary>
public sealed record FeedbackInboxPage(
    IReadOnlyList<FeedbackInboxItem> Items,
    int TotalCount,
    int Page,
    int PageSize)
{
    /// <summary>Whether items matching the filter remain after this page.</summary>
    public bool HasMore => (long)Page * PageSize < TotalCount;
}

/// <summary>
/// One answered inbox listing: the page, or the one refusal an unknown filter value earned. A
/// refusal reads nothing at all - not the feedback, not the fleet.
/// </summary>
public sealed record FeedbackInboxPageAttempt(FeedbackInboxPage? Page, string? Refusal)
{
    public static FeedbackInboxPageAttempt Listed(FeedbackInboxPage page) => new(page, null);

    public static FeedbackInboxPageAttempt Refused(string refusal) => new(null, refusal);
}

/// <summary>
/// The two figures the Dashboard's feedback alert reads (issue #1414): how much feedback is still
/// <see cref="CustomerFeedbackStatus.New"/>, and how much of that is urgent.
/// <see cref="NewUrgentCount"/> is a subset of <see cref="NewCount"/>, never a figure beside it -
/// which is why both are read in one statement rather than two.
/// </summary>
public sealed record FeedbackCounts(int NewCount, int NewUrgentCount);

/// <summary>
/// One private note an operator added to a feedback item (issue #1413), as the detail publishes it.
///
/// <para>The author's own membership is <em>stored</em> on the row and is deliberately not published
/// here: a member's name and address are guarded by <c>Members.Manage</c>, and this surface carries
/// <c>Inventory.Operate</c>. What the inbox needs is the note and when it was written.</para>
/// </summary>
public sealed record FeedbackNoteView(long Id, string Note, DateTime CreatedAtUtc);

/// <summary>
/// One feedback item in full, as <c>GET api/feedback/{id}</c> and both writes answer it.
///
/// <para><see cref="ReplyEmail"/> is the address the customer offered, and it is read only for a
/// caller who is a real member of the business: in a read-only support session and under a role
/// preview it is never read, so there is nothing to withhold on the way out (issue #1413, decision
/// D3). <see cref="Notes"/> is append-only and oldest first.</para>
/// </summary>
public sealed record FeedbackDetail(
    long Id,
    DateTime ReceivedAtUtc,
    long MachineId,
    string MachineName,
    string? SiteName,
    CustomerFeedbackCategory Category,
    bool IsUrgent,
    CustomerFeedbackStatus Status,
    int? Rating,
    string Message,
    string? ProductName,
    string? SelectionCode,
    string? ReplyEmail,
    int Revision,
    DateTime? ResolvedAtUtc,
    DateTime? StatusChangedAtUtc,
    IReadOnlyList<FeedbackNoteView> Notes);

/// <summary>How one inbox write was answered.</summary>
public enum FeedbackWriteOutcome
{
    Succeeded,

    /// <summary>No feedback of the caller's business has that id - another business's is one of these.</summary>
    NotFound,

    /// <summary>The request cannot be applied (a validation refusal, with its sentence).</summary>
    Refused,

    /// <summary>The presented revision is not the current one; nothing was written.</summary>
    Conflict,
}

/// <summary>
/// The answer to one inbox write. <see cref="Item"/> is the item as it now stands - the change for a
/// success, and the state the caller has to reapply onto for a conflict, which is what keeps a note
/// from being lost silently.
/// </summary>
public sealed record FeedbackWriteAttempt(FeedbackWriteOutcome Outcome, string? Refusal, FeedbackDetail? Item)
{
    public static FeedbackWriteAttempt Succeeded(FeedbackDetail item) =>
        new(FeedbackWriteOutcome.Succeeded, null, item);

    public static FeedbackWriteAttempt NotFound() => new(FeedbackWriteOutcome.NotFound, null, null);

    public static FeedbackWriteAttempt Refused(string refusal) => new(FeedbackWriteOutcome.Refused, refusal, null);

    public static FeedbackWriteAttempt Conflict(string refusal, FeedbackDetail current) =>
        new(FeedbackWriteOutcome.Conflict, refusal, current);
}

/// <summary>
/// Everything one inbox write needs, decided by the use case before the store is called. Exactly one
/// of <see cref="Status"/> and <see cref="Note"/> is set: a status change and a note are separate
/// routes, and neither carries the other.
/// </summary>
/// <param name="FeedbackId">The feedback item, as the route named it.</param>
/// <param name="ExpectedRevision">The revision the caller last read.</param>
/// <param name="Status">The status to move to, for a status change.</param>
/// <param name="Note">The validated, trimmed note to append, for a note.</param>
/// <param name="Author">Whose membership is making the change.</param>
/// <param name="AtUtc">When.</param>
public sealed record FeedbackInboxWrite(
    long FeedbackId,
    int ExpectedRevision,
    CustomerFeedbackStatus? Status,
    string? Note,
    ActorIdentity Author,
    DateTime AtUtc);

/// <summary>
/// The narrow persistence port of the operator's feedback inbox (issue #1413). Every statement
/// behind it is an ordinary tenant-owned read or write in the caller's own resolved scope: the
/// central query filters narrow it to the caller's business and <c>BusinessOwnershipEnforcer</c>
/// stamps it, with no <c>IgnoreQueryFilters</c> and no write lease anywhere - the anonymous
/// submission route's reviewed window (issue #1425) is not reached from here at all.
/// </summary>
public interface IFeedbackInboxStore
{
    /// <summary>One bounded page of the business's feedback, newest first, with the total the filter matches.</summary>
    Task<FeedbackInboxResult> ListAsync(FeedbackInboxFilter filter, CancellationToken cancellationToken);

    /// <summary>
    /// The business's new and new-and-urgent counts, for the Dashboard alert. Both figures come from
    /// <b>one</b> statement, so they describe one snapshot of the table: read separately, a
    /// submission arriving between the two reads could answer with an urgent count the total beside
    /// it does not include.
    /// </summary>
    Task<FeedbackCounts> CountAsync(CancellationToken cancellationToken);

    /// <summary>
    /// One feedback item of the caller's business with its notes, or <c>null</c> when the business
    /// has no such item. <paramref name="includeReplyEmail"/> decides whether the customer's reply
    /// address is read at all; when it is <c>false</c> the column is not projected, so the address
    /// never leaves the database.
    /// </summary>
    Task<FeedbackDetail?> FindAsync(long id, bool includeReplyEmail, CancellationToken cancellationToken);

    /// <summary>
    /// Applies one change inside one write-locked transaction: the item is re-read in the lock, its
    /// revision compared with the one the caller presented, and the change written or refused. The
    /// item's revision increases with every committed change, a status change records the instant it
    /// happened and the resolved instant <see cref="CustomerFeedbackInboxPolicy.ResolvedAtFor"/>
    /// decides, and a note is appended and never replaced.
    /// </summary>
    Task<FeedbackWriteAttempt> WriteAsync(FeedbackInboxWrite write, CancellationToken cancellationToken);
}

/// <summary>
/// The site name of the business's machines, as the live fleet currently stands (issue #1413).
///
/// <para>It is a port rather than a use-case composition because it is failure-tolerant adapter
/// behaviour: a site exists only in the sales provider's own data (there is no local site record),
/// so answering "which site is this machine at?" means reading the provider's fleet, and <b>a
/// provider failure must leave the inbox working with no site rather than fail it</b>. Swallowing a
/// failure is only safe where every way the provider can fail is visible, which is the adapter.</para>
///
/// <para>The contract is deliberately plural and bounded: one answer for the whole page, from
/// <b>one</b> fleet read, with no per-item provider call of any kind.</para>
/// </summary>
public interface IFeedbackSiteNameResolver
{
    /// <summary>
    /// The current site name of each of the given local machines that the provider both names and
    /// places at a site. A machine with no entry has no site name to show - because the business has
    /// no usable Nayax connection, because no provider id is recorded on it, because the fleet
    /// places it at no site, or because the fleet read failed. An empty request reads nothing at all.
    /// </summary>
    Task<IReadOnlyDictionary<long, string>> ResolveAsync(
        IReadOnlyCollection<long> localMachineIds, CancellationToken cancellationToken);
}
