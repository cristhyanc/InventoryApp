using Inventory.Application.Access;
using Inventory.Application.Feedback.Inbox;
using Inventory.Application.Machines;
using Inventory.Application.Tenancy;
using Inventory.Domain.Feedback;
using Inventory.Domain.Tenancy;
using InventoryApi.Tests.Application.Access;
using InventoryApi.Tests.Application.Tenancy;
using InventoryApi.Tests.Application.Time;
using Moq;
using Xunit;

namespace InventoryApi.Tests.Application.Feedback;

/// <summary>
/// The four decisions the operator's feedback inbox owns (issue #1413), over fixed stores and with
/// no database, HTTP pipeline or provider: an unknown filter value is refused and reads nothing, a
/// requested date range is a pair of business days, the customer's reply address is read only for a
/// real member, and the site name costs one provider read for the whole page.
///
/// <para>The relational behaviour - paging, ordering, the revision comparison and the notes - is
/// <c>InventoryApi.Tests.Adapters.Persistence.EfFeedbackInboxStoreTests</c>, and the published
/// shape over the real pipeline is <c>InventoryApi.Tests.Controllers.FeedbackInboxApiTests</c>.</para>
/// </summary>
public class FeedbackInboxTests
{
    private const int BusinessId = 7;
    private const long MachineId = 42;

    private static readonly DateTime NowUtc = new(2026, 12, 21, 4, 15, 0, DateTimeKind.Utc);

    private static ActorIdentity Author()
    {
        Assert.True(ActorIdentity.TryCreate(
            "99999999-9999-9999-9999-999999999999", "11111111-1111-1111-1111-111111111111", out var actor));
        return actor!;
    }

    /// <summary>
    /// A filter value the vocabulary does not declare is one fixed sentence, and nothing is read at
    /// all: an ignored filter would answer a question nobody asked, with more rows than the caller
    /// expected.
    /// </summary>
    [Theory]
    [InlineData("Urgent", null, "Filter by one of ProductSuggestion")]
    [InlineData(null, "Archived", "Filter by one of New, InProgress or Resolved.")]
    [InlineData("general", null, "Filter by one of ProductSuggestion")]
    public async Task An_unknown_category_or_status_is_refused_and_reads_nothing(
        string? category, string? status, string expectedStart)
    {
        var store = new FakeFeedbackInboxStore();
        var sites = new FakeFeedbackSiteNameResolver();
        var inbox = UseCase(store, sites);

        var attempt = await inbox.List(
            new FeedbackInboxQuery(Category: category, Status: status), CancellationToken.None);

        Assert.Null(attempt.Page);
        Assert.StartsWith(expectedStart, attempt.Refusal, StringComparison.Ordinal);
        Assert.Equal(0, store.ListCalls);
        Assert.Equal(0, sites.Calls);
    }

    /// <summary>
    /// A machine filter that is not one of the caller's own machines is an unknown filter value too.
    /// The activations read answers only for this business's own machines, so the refusal says
    /// nothing about whether the id exists in some other business.
    /// </summary>
    [Fact]
    public async Task A_machine_the_business_does_not_have_is_refused_and_reads_no_feedback()
    {
        var store = new FakeFeedbackInboxStore();
        var inbox = UseCase(store, new FakeFeedbackSiteNameResolver(), knownMachineIds: []);

        var attempt = await inbox.List(new FeedbackInboxQuery(MachineId: MachineId), CancellationToken.None);

        Assert.Equal(CustomerFeedbackInboxPolicy.UnknownMachineRefusal, attempt.Refusal);
        Assert.Equal(0, store.ListCalls);
    }

    /// <summary>
    /// A requested range is a pair of inclusive business dates: the lower boundary is the start of
    /// the first day and the upper is the start of the day <em>after</em> the last, exclusive, so
    /// everything received on the last business day is included whether that day is 23, 24 or 25
    /// hours long.
    /// </summary>
    [Fact]
    public async Task A_requested_range_becomes_the_business_days_own_utc_boundaries()
    {
        var store = new FakeFeedbackInboxStore();
        var inbox = UseCase(store, new FakeFeedbackSiteNameResolver());

        await inbox.List(
            new FeedbackInboxQuery(
                From: new DateTime(2026, 12, 1, 23, 59, 0, DateTimeKind.Unspecified),
                To: new DateTime(2026, 12, 3, 0, 0, 0, DateTimeKind.Unspecified)),
            CancellationToken.None);

        var filter = Assert.Single(store.Filters);
        Assert.Equal(new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc), filter.ReceivedFromUtc);
        Assert.Equal(new DateTime(2026, 12, 4, 0, 0, 0, DateTimeKind.Utc), filter.ReceivedBeforeUtc);
    }

    /// <summary>
    /// A range whose last business day is the last date a calendar can represent is open at the top:
    /// that day has no day after it to begin an exclusive boundary at, and needs none, because
    /// nothing can be received after the last representable instant. The lower boundary is still the
    /// business day's own, so an inclusive "everything from December onwards" is one honest answer.
    ///
    /// <para>This is the regression for the arithmetic that used to overflow here: adding a day to
    /// the last date there is threw before the calendar was ever asked, so
    /// <c>GET /api/feedback?to=9999-12-31</c> failed instead of listing.</para>
    /// </summary>
    [Fact]
    public async Task A_range_ending_on_the_last_representable_date_is_open_at_the_top()
    {
        var store = new FakeFeedbackInboxStore();
        var inbox = UseCase(store, new FakeFeedbackSiteNameResolver());

        var attempt = await inbox.List(
            new FeedbackInboxQuery(From: new DateTime(2026, 12, 1), To: DateTime.MaxValue.Date),
            CancellationToken.None);

        var filter = Assert.Single(store.Filters);
        Assert.Equal(new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc), filter.ReceivedFromUtc);
        Assert.Null(filter.ReceivedBeforeUtc);
        Assert.Null(attempt.Refusal);
    }

    /// <summary>
    /// A page number far beyond the end names an offset calculated in 64 bits and bounded at the
    /// largest offset there can be, so it reads past the end - an empty page - and reports the page
    /// and size it was asked for.
    ///
    /// <para>This is the regression for the 32-bit multiplication: page 42,949,674 at 100 a page
    /// wrapped to an offset of 4 and served the first page's feedback again, which looks like a
    /// legitimate answer and is the dangerous direction.</para>
    /// </summary>
    [Fact]
    public async Task A_page_far_beyond_the_end_names_an_offset_that_cannot_wrap()
    {
        var store = new FakeFeedbackInboxStore();
        var inbox = UseCase(store, new FakeFeedbackSiteNameResolver());

        var attempt = await inbox.List(
            new FeedbackInboxQuery(Page: 42949674, PageSize: 100), CancellationToken.None);

        var filter = Assert.Single(store.Filters);
        Assert.Equal(CustomerFeedbackInboxPolicy.MaxSkip, filter.Skip);
        Assert.Equal(100, filter.Take);
        Assert.Equal(
            (42949674, 100, false),
            (attempt.Page!.Page, attempt.Page.PageSize, attempt.Page.HasMore));
        Assert.Empty(attempt.Page.Items);
    }

    /// <summary>
    /// The whole page's site names come from one provider read, with the machines asked about once
    /// and each machine named once however many pieces of feedback it has.
    /// </summary>
    [Fact]
    public async Task One_provider_read_names_every_machine_on_the_page()
    {
        var store = new FakeFeedbackInboxStore(Item(1, MachineId), Item(2, MachineId), Item(3, 43));
        var sites = new FakeFeedbackSiteNameResolver(new Dictionary<long, string>
        {
            [MachineId] = "Gym",
        });
        var inbox = UseCase(store, sites, knownMachineIds: [MachineId, 43]);

        var attempt = await inbox.List(new FeedbackInboxQuery(), CancellationToken.None);

        Assert.Equal(1, sites.Calls);
        Assert.Equal(new[] { MachineId, 43L }, sites.LastRequest);
        Assert.Equal(
            new string?[] { "Gym", "Gym", null },
            attempt.Page!.Items.Select(item => item.SiteName).ToArray());
    }

    /// <summary>
    /// A provider that names no site at all - no usable connection, no permission, an upstream
    /// failure - leaves every site <c>null</c> and the inbox otherwise complete. The adapter is what
    /// absorbs the failure; what this pins is that the use case publishes the business's own
    /// feedback regardless.
    /// </summary>
    [Fact]
    public async Task No_site_names_leaves_the_inbox_complete()
    {
        var store = new FakeFeedbackInboxStore(Item(1, MachineId));
        var inbox = UseCase(store, new FakeFeedbackSiteNameResolver(), knownMachineIds: [MachineId]);

        var attempt = await inbox.List(new FeedbackInboxQuery(), CancellationToken.None);

        var item = Assert.Single(attempt.Page!.Items);
        Assert.Null(item.SiteName);
        Assert.Equal(1L, item.Id);
    }

    /// <summary>
    /// A page with no feedback on it costs no provider read at all: there is no machine to name.
    /// </summary>
    [Fact]
    public async Task An_empty_page_costs_no_provider_read()
    {
        var sites = new FakeFeedbackSiteNameResolver();
        var inbox = UseCase(new FakeFeedbackInboxStore(), sites);

        await inbox.List(new FeedbackInboxQuery(), CancellationToken.None);

        Assert.Equal(0, sites.Calls);
    }

    /// <summary>
    /// A real member's detail read asks for the customer's reply address; a read-only support
    /// session and a role preview do not, so the address is never read rather than stripped on the
    /// way out. A support session makes no provider read either, because it resolves no Nayax
    /// credentials at all (issue #551).
    /// </summary>
    [Fact]
    public async Task The_reply_address_is_read_only_for_a_real_member()
    {
        var member = new FakeFeedbackInboxStore();
        var read = await UseCase(member, new FakeFeedbackSiteNameResolver()).Find(1, CancellationToken.None);
        Assert.Equal(new[] { true }, member.ReplyEmailRequests.ToArray());
        Assert.Equal("customer@example.com", read!.ReplyEmail);

        var preview = new FakeFeedbackInboxStore();
        var previewed = await UseCase(
                preview,
                new FakeFeedbackSiteNameResolver(),
                rolePreview: FakeRolePreviewAccessor.Previewing(BusinessRole.Owner))
            .Find(1, CancellationToken.None);
        Assert.Equal(new[] { false }, preview.ReplyEmailRequests.ToArray());
        Assert.Null(previewed!.ReplyEmail);

        var support = new FakeFeedbackInboxStore();
        var supportSites = new FakeFeedbackSiteNameResolver();
        var supported = await UseCase(support, supportSites, businessScope: SupportSession())
            .Find(1, CancellationToken.None);
        Assert.Equal(new[] { false }, support.ReplyEmailRequests.ToArray());
        Assert.Null(supported!.ReplyEmail);
        Assert.Equal(0, supportSites.Calls);
    }

    /// <summary>
    /// Both writes present the revision the caller read, and a request with none is refused before
    /// the store is reached - never treated as "whatever is current", which is the one answer that
    /// could overwrite a colleague.
    /// </summary>
    [Fact]
    public async Task A_write_without_a_revision_is_refused_and_writes_nothing()
    {
        var store = new FakeFeedbackInboxStore();
        var inbox = UseCase(store, new FakeFeedbackSiteNameResolver());

        var status = await inbox.SetStatus(1, "Resolved", null, CancellationToken.None);
        var note = await inbox.AddNote(1, "Called the site", null, CancellationToken.None);

        Assert.Equal(CustomerFeedbackInboxPolicy.RevisionRequiredRefusal, status.Refusal);
        Assert.Equal(CustomerFeedbackInboxPolicy.RevisionRequiredRefusal, note.Refusal);
        Assert.Empty(store.Writes);
    }

    /// <summary>
    /// An undeclared status and a blank note are refused by the one rule each, before the store is
    /// reached, and a valid note reaches it trimmed with the author and the instant recorded.
    /// </summary>
    [Fact]
    public async Task A_status_is_validated_and_a_note_is_trimmed_before_the_store()
    {
        var store = new FakeFeedbackInboxStore();
        var inbox = UseCase(store, new FakeFeedbackSiteNameResolver());

        Assert.Equal(
            CustomerFeedbackInboxPolicy.UnknownStatusChangeRefusal,
            (await inbox.SetStatus(1, "Archived", 1, CancellationToken.None)).Refusal);
        Assert.Equal(
            CustomerFeedbackInboxPolicy.NoteRequiredRefusal,
            (await inbox.AddNote(1, "   ", 1, CancellationToken.None)).Refusal);
        Assert.Empty(store.Writes);

        await inbox.AddNote(1, "  Called the site  ", 3, CancellationToken.None);

        var write = Assert.Single(store.Writes);
        Assert.Equal(
            (1L, 3, (CustomerFeedbackStatus?)null, "Called the site", NowUtc),
            (write.FeedbackId, write.ExpectedRevision, write.Status, write.Note, write.AtUtc));
        Assert.Equal(Author(), write.Author);
    }

    private static FeedbackInboxItem Item(long id, long machineId) =>
        new(
            id,
            NowUtc,
            machineId,
            "Lobby",
            null,
            CustomerFeedbackCategory.General,
            false,
            CustomerFeedbackStatus.New,
            null,
            "Nice machine",
            1,
            null,
            null,
            0);

    private static BusinessScope Resolved()
    {
        var scope = new BusinessScope();
        scope.Resolve(Inventory.Domain.Tenancy.BusinessId.From(BusinessId));
        return scope;
    }

    private static BusinessScope SupportSession()
    {
        var scope = new BusinessScope();
        scope.ResolveForSupportSession(Inventory.Domain.Tenancy.BusinessId.From(BusinessId));
        return scope;
    }

    private static FeedbackInbox UseCase(
        FakeFeedbackInboxStore store,
        FakeFeedbackSiteNameResolver sites,
        IBusinessScope? businessScope = null,
        IRolePreviewAccessor? rolePreview = null,
        long[]? knownMachineIds = null)
    {
        var machines = new Mock<ILocalMachineStore>();
        machines
            .Setup(x => x.GetActivationsAsync(It.IsAny<IReadOnlyCollection<long>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((IReadOnlyCollection<long> ids, CancellationToken _) =>
                ids.Where(id => (knownMachineIds ?? [MachineId]).Contains(id))
                    .ToDictionary(id => id, id => new LocalMachineActivation(id, true)));

        return new FeedbackInbox(
            store,
            sites,
            machines.Object,
            new FakeBusinessCalendar(NowUtc),
            businessScope ?? Resolved(),
            rolePreview ?? new FakeRolePreviewAccessor(),
            FakeAuthenticatedActorAccessor.Identified(Author()),
            new FakeClock(NowUtc));
    }

    /// <summary>
    /// Answers with whatever a test arranged and records what it was asked, so "nothing was read"
    /// and "the reply address was not asked for" are assertable facts rather than inferences.
    /// </summary>
    private sealed class FakeFeedbackInboxStore : IFeedbackInboxStore
    {
        private readonly IReadOnlyList<FeedbackInboxItem> _items;

        public FakeFeedbackInboxStore(params FeedbackInboxItem[] items) => _items = items;

        public int ListCalls { get; private set; }

        public List<FeedbackInboxFilter> Filters { get; } = [];

        public List<bool> ReplyEmailRequests { get; } = [];

        public List<FeedbackInboxWrite> Writes { get; } = [];

        public Task<FeedbackInboxResult> ListAsync(
            FeedbackInboxFilter filter, CancellationToken cancellationToken)
        {
            ListCalls++;
            Filters.Add(filter);
            return Task.FromResult(new FeedbackInboxResult(_items, _items.Count));
        }

        public Task<FeedbackCounts> CountAsync(CancellationToken cancellationToken) =>
            Task.FromResult(new FeedbackCounts(_items.Count, 0));

        public Task<FeedbackDetail?> FindAsync(long id, bool includeReplyEmail, CancellationToken cancellationToken)
        {
            ReplyEmailRequests.Add(includeReplyEmail);
            return Task.FromResult<FeedbackDetail?>(new FeedbackDetail(
                id,
                NowUtc,
                MachineId,
                "Lobby",
                null,
                CustomerFeedbackCategory.General,
                false,
                CustomerFeedbackStatus.New,
                null,
                "Nice machine",
                null,
                null,
                includeReplyEmail ? "customer@example.com" : null,
                1,
                null,
                null,
                []));
        }

        public Task<FeedbackWriteAttempt> WriteAsync(FeedbackInboxWrite write, CancellationToken cancellationToken)
        {
            Writes.Add(write);
            return Task.FromResult(FeedbackWriteAttempt.NotFound());
        }
    }

    /// <summary>Names whatever a test arranged, counting the reads so "one per request" is assertable.</summary>
    private sealed class FakeFeedbackSiteNameResolver : IFeedbackSiteNameResolver
    {
        private readonly IReadOnlyDictionary<long, string> _sites;

        public FakeFeedbackSiteNameResolver(IReadOnlyDictionary<long, string>? sites = null) =>
            _sites = sites ?? new Dictionary<long, string>();

        public int Calls { get; private set; }

        public IReadOnlyList<long> LastRequest { get; private set; } = [];

        public Task<IReadOnlyDictionary<long, string>> ResolveAsync(
            IReadOnlyCollection<long> localMachineIds, CancellationToken cancellationToken)
        {
            Calls++;
            LastRequest = [.. localMachineIds];
            return Task.FromResult(_sites);
        }
    }
}
