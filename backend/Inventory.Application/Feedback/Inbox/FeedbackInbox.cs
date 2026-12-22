using Inventory.Application.Access;
using Inventory.Application.Machines;
using Inventory.Application.Tenancy;
using Inventory.Application.Time;
using Inventory.Domain.Feedback;
using Inventory.Domain.Tenancy;

namespace Inventory.Application.Feedback.Inbox;

/// <summary>
/// The operator's feedback inbox (issue #1413, third child of #1424): list and filter the feedback
/// customers sent about this business's machines, read one in full, record what was done about it,
/// and keep a private note beside it.
///
/// <para>It is the signed-in counterpart of <see cref="Public.PublicFeedback"/> and shares nothing
/// with it but the table: this runs in the caller's own <em>resolved</em> business scope, behind
/// <c>Inventory.Operate</c> (the repository owner's decision D3 of 14 December 2026), with the
/// ordinary tenant query filters and ownership enforcement and no lease and no filter-ignoring read
/// anywhere on the path.</para>
///
/// <para><b>Four decisions live here and nowhere else.</b></para>
///
/// <list type="number">
///   <item><b>An unknown filter value is refused, never ignored.</b> A category, status or machine
///   the business does not have is one fixed sentence and a <c>400</c>, because a filter that was
///   quietly dropped would answer a question nobody asked - with more rows than the caller expected,
///   which is the dangerous direction. Nothing is read when a filter is refused.</item>
///   <item><b>A requested date range is a pair of inclusive business days</b>, converted here to the
///   UTC boundaries of those days through <see cref="IBusinessCalendar"/> - start inclusive, end
///   exclusive - which stays correct across a daylight-saving transition because the calendar
///   resolves each boundary in its own offset (AGENTS.md § Reporting dates and filters). A range
///   ending on the last date a calendar can represent is simply open at the top: that day has no day
///   after it, and nothing can be received later, so the inclusive answer is every row.</item>
///   <item><b>The customer's reply address is read only for a real member.</b> In a read-only
///   support session the business is somebody else's to look at, and under a role preview the answer
///   is deliberately the previewed member's; in both the address is not read at all, so there is
///   nothing to strip on the way out. Both facts come from the central accessors - the scope state
///   <c>NayaxRequestCredentialProvider</c> itself refuses in, and the one role-preview resolution
///   every other consumer asks - never from a second rule about who the caller is.</item>
///   <item><b>The site name costs one fleet read for the whole answer, and never fails the
///   inbox.</b> <see cref="IFeedbackSiteNameResolver"/> is asked once per request, for every machine
///   on the page at once, and a business with no usable provider simply has no site names. A support
///   session resolves no Nayax credentials at all (issue #551), so it is not asked there.</item>
/// </list>
///
/// <para><b>Both writes present the revision the caller read.</b> The store re-reads the item inside
/// SQLite's write lock and compares it, so the authoritative read, the comparison and the mutation
/// are one operation; a stale revision is a conflict carrying the item as it now stands, and nothing
/// is written. That is what keeps a colleague's note from being lost to a simultaneous edit: a note
/// written against a revision that has moved is refused with the note that moved it, for the caller
/// to reapply.</para>
/// </summary>
public sealed class FeedbackInbox
{
    /// <summary>The answer when no site is asked for or none can be: no machine has one.</summary>
    private static readonly IReadOnlyDictionary<long, string> NoSites = new Dictionary<long, string>();

    private readonly IFeedbackInboxStore _store;
    private readonly IFeedbackSiteNameResolver _siteNames;
    private readonly ILocalMachineStore _machines;
    private readonly IBusinessCalendar _calendar;
    private readonly IBusinessScope _businessScope;
    private readonly IRolePreviewAccessor _rolePreview;
    private readonly IAuthenticatedActorAccessor _actorAccessor;
    private readonly IClock _clock;

    public FeedbackInbox(
        IFeedbackInboxStore store,
        IFeedbackSiteNameResolver siteNames,
        ILocalMachineStore machines,
        IBusinessCalendar calendar,
        IBusinessScope businessScope,
        IRolePreviewAccessor rolePreview,
        IAuthenticatedActorAccessor actorAccessor,
        IClock clock)
    {
        _store = store;
        _siteNames = siteNames;
        _machines = machines;
        _calendar = calendar;
        _businessScope = businessScope;
        _rolePreview = rolePreview;
        _actorAccessor = actorAccessor;
        _clock = clock;
    }

    /// <summary>
    /// One bounded page of the business's feedback, newest first, or the one refusal an unknown
    /// filter value earned.
    /// </summary>
    public async Task<FeedbackInboxPageAttempt> List(FeedbackInboxQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);

        CustomerFeedbackCategory? category = null;
        if (query.Category is not null)
        {
            if (!CustomerFeedbackInboxPolicy.TryParseCategory(query.Category, out var parsed))
                return FeedbackInboxPageAttempt.Refused(CustomerFeedbackInboxPolicy.UnknownCategoryRefusal);
            category = parsed;
        }

        CustomerFeedbackStatus? status = null;
        if (query.Status is not null)
        {
            if (!CustomerFeedbackInboxPolicy.TryParseStatus(query.Status, out var parsed))
                return FeedbackInboxPageAttempt.Refused(CustomerFeedbackInboxPolicy.UnknownStatusRefusal);
            status = parsed;
        }

        // A machine the caller's business does not have is an unknown filter value too. The
        // activations read answers only for this business's own machines - a machine of another
        // business is simply absent - so the refusal says nothing about whether the id exists
        // anywhere else.
        if (query.MachineId is { } machineId)
        {
            var machines = await _machines.GetActivationsAsync([machineId], cancellationToken).ConfigureAwait(false);
            if (!machines.ContainsKey(machineId))
                return FeedbackInboxPageAttempt.Refused(CustomerFeedbackInboxPolicy.UnknownMachineRefusal);
        }

        var (page, pageSize) = CustomerFeedbackInboxPolicy.ResolvePaging(query.Page, query.PageSize);

        var result = await _store
            .ListAsync(
                new FeedbackInboxFilter(
                    query.MachineId,
                    category,
                    status,
                    query.From is { } from ? _calendar.StartOfBusinessDayUtc(from.Date) : null,
                    // The day after the requested last business day begins: an exclusive upper
                    // boundary includes everything received on the last day whether that day is 23,
                    // 24 or 25 hours long. The last date a calendar can represent has no day after
                    // it and needs none, so the policy answers that one with no upper boundary at
                    // all rather than an addition that would overflow before the calendar is asked.
                    query.To is { } to
                    && CustomerFeedbackInboxPolicy.ExclusiveEndBusinessDate(to) is { } endExclusive
                        ? _calendar.StartOfBusinessDayUtc(endExclusive)
                        : null,
                    query.Urgent == true,
                    CustomerFeedbackInboxPolicy.ResolveSkip(page, pageSize),
                    pageSize),
                cancellationToken)
            .ConfigureAwait(false);

        var items = await WithSiteNamesAsync(result.Items, cancellationToken).ConfigureAwait(false);
        return FeedbackInboxPageAttempt.Listed(new FeedbackInboxPage(items, result.TotalCount, page, pageSize));
    }

    /// <summary>The Dashboard alert's two figures (issue #1414). It makes no provider call at all.</summary>
    public Task<FeedbackCounts> Counts(CancellationToken cancellationToken) =>
        _store.CountAsync(cancellationToken);

    /// <summary>
    /// One feedback item in full, or <c>null</c> when the caller's business has no such item - which
    /// is what another business's id is.
    /// </summary>
    public async Task<FeedbackDetail?> Find(long id, CancellationToken cancellationToken)
    {
        var item = await _store
            .FindAsync(id, await IsRealMemberAsync(cancellationToken).ConfigureAwait(false), cancellationToken)
            .ConfigureAwait(false);

        return item is null ? null : await WithSiteNameAsync(item, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Moves one item to <paramref name="status"/>, which may be any of the three - reopening a
    /// resolved item included.
    /// </summary>
    public async Task<FeedbackWriteAttempt> SetStatus(
        long id, string? status, int? expectedRevision, CancellationToken cancellationToken)
    {
        if (!CustomerFeedbackInboxPolicy.TryParseStatus(status, out var parsed))
            return FeedbackWriteAttempt.Refused(CustomerFeedbackInboxPolicy.UnknownStatusChangeRefusal);

        return await WriteAsync(id, expectedRevision, parsed, null, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Appends one private note. Notes are append-only: nothing edits or removes one.</summary>
    public async Task<FeedbackWriteAttempt> AddNote(
        long id, string? note, int? expectedRevision, CancellationToken cancellationToken)
    {
        if (CustomerFeedbackInboxPolicy.ValidateNote(note) is { } invalid)
            return FeedbackWriteAttempt.Refused(invalid);

        return await WriteAsync(
                id,
                expectedRevision,
                null,
                CustomerFeedbackInboxPolicy.NormalizeNote(note!),
                cancellationToken)
            .ConfigureAwait(false);
    }

    private async Task<FeedbackWriteAttempt> WriteAsync(
        long id,
        int? expectedRevision,
        CustomerFeedbackStatus? status,
        string? note,
        CancellationToken cancellationToken)
    {
        if (expectedRevision is not { } revision)
            return FeedbackWriteAttempt.Refused(CustomerFeedbackInboxPolicy.RevisionRequiredRefusal);

        var actor = _actorAccessor.GetCurrentActor().Actor
            ?? throw new BusinessAccessDeniedException(BusinessAccessDenialReason.NotAuthenticated);

        var attempt = await _store
            .WriteAsync(new FeedbackInboxWrite(id, revision, status, note, actor, _clock.UtcNow), cancellationToken)
            .ConfigureAwait(false);

        // A write is only ever made by a real member - a support session and a role preview are
        // refused by the central method rules before the controller runs - so the item it answers
        // with carries the reply address the caller may already see, and the site name the same
        // single fleet read resolves for a listing.
        return attempt.Item is { } item
            ? attempt with { Item = await WithSiteNameAsync(item, cancellationToken).ConfigureAwait(false) }
            : attempt;
    }

    /// <summary>
    /// Whether this request is being answered as somebody who really is a member of the business.
    /// A read-only support session resolves a business it is not a member of, and a role preview is
    /// deliberately answered as the previewed role rather than as the administrator.
    /// </summary>
    private async Task<bool> IsRealMemberAsync(CancellationToken cancellationToken) =>
        _businessScope.State == BusinessScopeState.Resolved
        && !(await _rolePreview.ResolveAsync(cancellationToken).ConfigureAwait(false)).IsActive;

    private async Task<IReadOnlyList<FeedbackInboxItem>> WithSiteNamesAsync(
        IReadOnlyList<FeedbackInboxItem> items, CancellationToken cancellationToken)
    {
        var sites = await SiteNamesAsync(
                items.Select(item => item.MachineId).Distinct().ToList(), cancellationToken)
            .ConfigureAwait(false);

        return sites.Count == 0
            ? items
            : items.Select(item => item with { SiteName = SiteOf(sites, item.MachineId) }).ToList();
    }

    private async Task<FeedbackDetail> WithSiteNameAsync(FeedbackDetail item, CancellationToken cancellationToken)
    {
        var sites = await SiteNamesAsync([item.MachineId], cancellationToken).ConfigureAwait(false);
        return item with { SiteName = SiteOf(sites, item.MachineId) };
    }

    /// <summary>
    /// The one provider read of the whole request, or nothing at all in a support session: those
    /// resolve no Nayax credentials, so asking would always be refused (issue #551), exactly as the
    /// home Dashboard declines to start its fleet read there (issue #552).
    /// </summary>
    private Task<IReadOnlyDictionary<long, string>> SiteNamesAsync(
        IReadOnlyCollection<long> machineIds, CancellationToken cancellationToken) =>
        _businessScope.State == BusinessScopeState.SupportReadOnly || machineIds.Count == 0
            ? Task.FromResult(NoSites)
            : _siteNames.ResolveAsync(machineIds, cancellationToken);

    private static string? SiteOf(IReadOnlyDictionary<long, string> sites, long machineId) =>
        sites.TryGetValue(machineId, out var name) ? name : null;
}
