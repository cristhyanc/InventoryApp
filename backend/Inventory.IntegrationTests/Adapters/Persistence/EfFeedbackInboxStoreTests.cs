using System.Data.Common;
using Inventory.Application.Feedback.Inbox;
using Inventory.Domain.Feedback;
using Inventory.Domain.Machines;
using Inventory.Domain.Tenancy;
using Inventory.Infrastructure.Data;
using Inventory.Infrastructure.Models;
using Inventory.Infrastructure.Persistence;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Xunit;

namespace InventoryApi.Tests.Adapters.Persistence;

/// <summary>
/// The persistence of the operator's feedback inbox (issue #1413) against the relational schema:
/// ordering and paging, every filter, the counts, the reply address that is not projected for a
/// caller who may not see it, the append-only notes, and the revision comparison that is what keeps
/// a colleague's note from being lost.
///
/// <para>Every statement here is an ordinary tenant-owned read or write in the caller's own resolved
/// scope: these tests use <c>TestAppDbContext.For(options, businessId)</c>, so the central query
/// filters and <c>BusinessOwnershipEnforcer</c> are fully in force and a second business's feedback
/// proves the isolation rather than a predicate written in the adapter.</para>
/// </summary>
public class EfFeedbackInboxStoreTests
{
    private const int BusinessA = 1;
    private const int BusinessB = 2;

    private static readonly DateTime Received = new(2026, 12, 18, 2, 0, 0, DateTimeKind.Utc);

    private static readonly DateTime WrittenAt = new(2026, 12, 21, 4, 15, 0, DateTimeKind.Utc);

    /// <summary>
    /// The inbox is newest first, bounded by the page it was asked for, and reports the total the
    /// filter matched rather than the number of rows served.
    /// </summary>
    [Fact]
    public async Task The_inbox_is_newest_first_and_bounded_by_its_page()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        var options = await CreateSqliteAsync(connection);
        var machine = await SeedMachineAsync(options, BusinessA, "Lobby");
        for (var day = 1; day <= 5; day++)
        {
            await SeedFeedbackAsync(options, BusinessA, machine, receivedAtUtc: Received.AddDays(day));
        }

        await using var db = TestAppDbContext.For(options, BusinessA);
        var page = await new EfFeedbackInboxStore(db).ListAsync(Filter(skip: 0, take: 2), CancellationToken.None);

        Assert.Equal(5, page.TotalCount);
        Assert.Equal(
            [Received.AddDays(5), Received.AddDays(4)],
            page.Items.Select(item => item.ReceivedAtUtc));
        Assert.All(page.Items, item => Assert.Equal("Lobby", item.MachineName));
    }

    /// <summary>
    /// A page whose offset is past every row the filter matched is empty and still reports the
    /// honest total: the five submissions are there, this page simply names none of them. The offset
    /// asserted here is the exact one the use case bounds a far-beyond-the-end page at
    /// (<see cref="CustomerFeedbackInboxPolicy.MaxSkip"/>), so what the relational store does with it
    /// is pinned rather than assumed - the page that used to wrap to an offset of 4 and serve the
    /// first page's feedback again.
    /// </summary>
    [Fact]
    public async Task A_page_past_every_row_is_empty_and_still_counts_them_all()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        var options = await CreateSqliteAsync(connection);
        var machine = await SeedMachineAsync(options, BusinessA, "Lobby");
        for (var day = 1; day <= 5; day++)
        {
            await SeedFeedbackAsync(options, BusinessA, machine, receivedAtUtc: Received.AddDays(day));
        }

        await using var db = TestAppDbContext.For(options, BusinessA);
        var store = new EfFeedbackInboxStore(db);

        var beyond = await store.ListAsync(
            Filter(skip: CustomerFeedbackInboxPolicy.MaxSkip, take: 100), CancellationToken.None);

        Assert.Empty(beyond.Items);
        Assert.Equal(5, beyond.TotalCount);

        // The same five rows are still exactly one page away, so the empty answer above is the
        // offset's doing and not an empty table.
        var first = await store.ListAsync(Filter(take: 100), CancellationToken.None);
        Assert.Equal(5, first.Items.Count);
    }

    /// <summary>
    /// Another business's feedback is not in the answer, is not counted, and cannot be read by id -
    /// which is what makes another business's id a <c>404</c> at the boundary.
    /// </summary>
    [Fact]
    public async Task Another_businesss_feedback_is_neither_listed_counted_nor_readable()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        var options = await CreateSqliteAsync(connection);
        var ours = await SeedMachineAsync(options, BusinessA, "Lobby");
        var theirs = await SeedMachineAsync(options, BusinessB, "Their lobby");
        await SeedFeedbackAsync(options, BusinessA, ours);
        var foreignId = await SeedFeedbackAsync(options, BusinessB, theirs);

        await using var db = TestAppDbContext.For(options, BusinessA);
        var store = new EfFeedbackInboxStore(db);

        var page = await store.ListAsync(Filter(), CancellationToken.None);
        Assert.Equal(1, page.TotalCount);
        Assert.Equal(1, (await store.CountAsync(CancellationToken.None)).NewCount);
        Assert.Null(await store.FindAsync(foreignId, includeReplyEmail: true, CancellationToken.None));
        Assert.Equal(
            FeedbackWriteOutcome.NotFound,
            (await store.WriteAsync(Write(foreignId, 1, CustomerFeedbackStatus.Resolved), CancellationToken.None))
                .Outcome);
    }

    /// <summary>
    /// Each filter narrows the answer, the urgent filter is exactly the two urgent categories, and
    /// the received-instant window is inclusive at the bottom and exclusive at the top - which is how
    /// the use case's business-day conversion includes a whole last day.
    /// </summary>
    [Fact]
    public async Task Every_filter_narrows_the_answer()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        var options = await CreateSqliteAsync(connection);
        var lobby = await SeedMachineAsync(options, BusinessA, "Lobby");
        var gym = await SeedMachineAsync(options, BusinessA, "Gym");
        await SeedFeedbackAsync(options, BusinessA, lobby, CustomerFeedbackCategory.MachineFault, Received);
        await SeedFeedbackAsync(options, BusinessA, lobby, CustomerFeedbackCategory.PaymentIssue, Received.AddDays(1));
        await SeedFeedbackAsync(options, BusinessA, gym, CustomerFeedbackCategory.Restock, Received.AddDays(2));
        var resolved = await SeedFeedbackAsync(
            options, BusinessA, gym, CustomerFeedbackCategory.General, Received.AddDays(3));

        await using var db = TestAppDbContext.For(options, BusinessA);
        var store = new EfFeedbackInboxStore(db);
        await store.WriteAsync(Write(resolved, 1, CustomerFeedbackStatus.Resolved), CancellationToken.None);

        Assert.Equal(2, (await store.ListAsync(Filter(machineId: lobby), CancellationToken.None)).TotalCount);
        Assert.Equal(
            1,
            (await store.ListAsync(Filter(category: CustomerFeedbackCategory.Restock), CancellationToken.None))
                .TotalCount);
        Assert.Equal(
            1,
            (await store.ListAsync(Filter(status: CustomerFeedbackStatus.Resolved), CancellationToken.None))
                .TotalCount);
        Assert.Equal(2, (await store.ListAsync(Filter(urgentOnly: true), CancellationToken.None)).TotalCount);

        // Inclusive from, exclusive before: the second and third items only.
        var window = await store.ListAsync(
            Filter(from: Received.AddDays(1), before: Received.AddDays(3)), CancellationToken.None);
        Assert.Equal(2, window.TotalCount);
        Assert.Equal(
            [Received.AddDays(2), Received.AddDays(1)],
            window.Items.Select(item => item.ReceivedAtUtc));
    }

    /// <summary>
    /// The counts are the Dashboard alert's two figures: everything still new, and the urgent subset
    /// of it. Anything the operator has moved on is in neither.
    /// </summary>
    [Fact]
    public async Task The_counts_are_the_new_items_and_their_urgent_subset()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        var options = await CreateSqliteAsync(connection);
        var machine = await SeedMachineAsync(options, BusinessA, "Lobby");
        var fault = await SeedFeedbackAsync(options, BusinessA, machine, CustomerFeedbackCategory.MachineFault);
        await SeedFeedbackAsync(options, BusinessA, machine, CustomerFeedbackCategory.PaymentIssue);
        await SeedFeedbackAsync(options, BusinessA, machine, CustomerFeedbackCategory.General);

        await using var db = TestAppDbContext.For(options, BusinessA);
        var store = new EfFeedbackInboxStore(db);
        Assert.Equal(new FeedbackCounts(3, 2), await store.CountAsync(CancellationToken.None));

        await store.WriteAsync(Write(fault, 1, CustomerFeedbackStatus.InProgress), CancellationToken.None);

        Assert.Equal(new FeedbackCounts(2, 1), await store.CountAsync(CancellationToken.None));
    }

    /// <summary>
    /// An inbox with nothing new in it is two zeroes - the one aggregate groups no row at all there,
    /// which is the case a single statement has to answer deliberately - and the figures count only
    /// the caller's own business: another business's new, urgent submission is in neither.
    /// </summary>
    [Fact]
    public async Task The_counts_are_zero_for_an_empty_inbox_and_ignore_another_business()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        var options = await CreateSqliteAsync(connection);
        var ours = await SeedMachineAsync(options, BusinessA, "Lobby");
        var theirs = await SeedMachineAsync(options, BusinessB, "Their lobby");

        await using (var empty = TestAppDbContext.For(options, BusinessA))
        {
            Assert.Equal(
                new FeedbackCounts(0, 0),
                await new EfFeedbackInboxStore(empty).CountAsync(CancellationToken.None));
        }

        await SeedFeedbackAsync(options, BusinessB, theirs, CustomerFeedbackCategory.MachineFault);

        await using (var stillEmpty = TestAppDbContext.For(options, BusinessA))
        {
            Assert.Equal(
                new FeedbackCounts(0, 0),
                await new EfFeedbackInboxStore(stillEmpty).CountAsync(CancellationToken.None));
        }

        await SeedFeedbackAsync(options, BusinessA, ours, CustomerFeedbackCategory.PaymentIssue);
        await SeedFeedbackAsync(options, BusinessA, ours, CustomerFeedbackCategory.General);

        await using var db = TestAppDbContext.For(options, BusinessA);
        Assert.Equal(
            new FeedbackCounts(2, 1),
            await new EfFeedbackInboxStore(db).CountAsync(CancellationToken.None));
    }

    /// <summary>
    /// <strong>The two figures are read in one statement, so they describe one snapshot of the
    /// table.</strong> Counted separately - everything new, then the urgent ones - an urgent
    /// submission arriving between the two reads is in the second figure and not in the total it is
    /// supposed to be a subset of, which is the <c>{ newCount: 0, newUrgentCount: 1 }</c> the
    /// Dashboard alert must never be given. One statement is what rules that interleaving out
    /// instead of making it unlikely: SQLite answers one statement from one consistent read of the
    /// table, so there is no instant between the figures for a submission to arrive in.
    /// </summary>
    [Fact]
    public async Task The_two_counts_are_read_in_one_statement()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        var options = await CreateSqliteAsync(connection);
        var machine = await SeedMachineAsync(options, BusinessA, "Lobby");
        await SeedFeedbackAsync(options, BusinessA, machine, CustomerFeedbackCategory.MachineFault);
        await SeedFeedbackAsync(options, BusinessA, machine, CustomerFeedbackCategory.General);

        var statements = new List<string>();
        await using var db = TestAppDbContext.For(
            WithReadRecording(connection, statements), BusinessA);

        var counts = await new EfFeedbackInboxStore(db).CountAsync(CancellationToken.None);

        Assert.Equal(new FeedbackCounts(2, 1), counts);
        var statement = Assert.Single(statements);
        Assert.Contains("CustomerFeedback", statement, StringComparison.Ordinal);
    }

    /// <summary>
    /// The customer's reply address is projected only when the caller may see it. The message,
    /// product name and note are returned exactly as stored, markup and all: nothing on this path
    /// interprets or escapes them.
    /// </summary>
    [Fact]
    public async Task The_reply_address_is_projected_only_when_asked_for_and_text_is_returned_as_stored()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        var options = await CreateSqliteAsync(connection);
        var machine = await SeedMachineAsync(options, BusinessA, "Lobby");
        var id = await SeedFeedbackAsync(
            options,
            BusinessA,
            machine,
            CustomerFeedbackCategory.ProductSuggestion,
            message: "<b>More</b> & better: Löwenbräu 5 > 3",
            productName: "<script>alert(1)</script>",
            replyEmail: "customer@example.com");

        await using var db = TestAppDbContext.For(options, BusinessA);
        var store = new EfFeedbackInboxStore(db);

        var member = await store.FindAsync(id, includeReplyEmail: true, CancellationToken.None);
        Assert.Equal("customer@example.com", member!.ReplyEmail);
        Assert.Equal("<b>More</b> & better: Löwenbräu 5 > 3", member.Message);
        Assert.Equal("<script>alert(1)</script>", member.ProductName);

        var withheld = await store.FindAsync(id, includeReplyEmail: false, CancellationToken.None);
        Assert.Null(withheld!.ReplyEmail);
        Assert.Equal(member.Message, withheld.Message);
    }

    /// <summary>
    /// Resolving records the instant the status changed and the instant the retention rule counts
    /// from; reopening clears the second and keeps the first, and every committed change moves the
    /// revision on.
    /// </summary>
    [Fact]
    public async Task Resolving_records_both_instants_and_reopening_clears_the_resolved_one()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        var options = await CreateSqliteAsync(connection);
        var machine = await SeedMachineAsync(options, BusinessA, "Lobby");
        var id = await SeedFeedbackAsync(options, BusinessA, machine);

        await using var db = TestAppDbContext.For(options, BusinessA);
        var store = new EfFeedbackInboxStore(db);

        var resolved = await store.WriteAsync(
            Write(id, 1, CustomerFeedbackStatus.Resolved), CancellationToken.None);
        Assert.Equal(FeedbackWriteOutcome.Succeeded, resolved.Outcome);
        Assert.Equal(
            (CustomerFeedbackStatus.Resolved, (DateTime?)WrittenAt, (DateTime?)WrittenAt, 2),
            (resolved.Item!.Status, resolved.Item.ResolvedAtUtc, resolved.Item.StatusChangedAtUtc,
                resolved.Item.Revision));

        var reopened = await store.WriteAsync(
            Write(id, 2, CustomerFeedbackStatus.InProgress, atUtc: WrittenAt.AddHours(1)), CancellationToken.None);
        Assert.Equal(
            (CustomerFeedbackStatus.InProgress, (DateTime?)null, (DateTime?)WrittenAt.AddHours(1), 3),
            (reopened.Item!.Status, reopened.Item.ResolvedAtUtc, reopened.Item.StatusChangedAtUtc,
                reopened.Item.Revision));
    }

    /// <summary>
    /// <strong>The rule the inbox exists to protect.</strong> Two colleagues both read revision 1.
    /// The first note commits and moves the revision; the second, still presenting 1, is refused with
    /// the item as it now stands - carrying the colleague's note - and writes nothing. Reapplying it
    /// against the revision the conflict reported stores both, oldest first, and neither note has
    /// been changed or removed.
    /// </summary>
    [Fact]
    public async Task A_stale_note_is_refused_with_the_colleagues_note_and_reapplying_keeps_both()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        var options = await CreateSqliteAsync(connection);
        var machine = await SeedMachineAsync(options, BusinessA, "Lobby");
        var id = await SeedFeedbackAsync(options, BusinessA, machine);

        await using var db = TestAppDbContext.For(options, BusinessA);
        var store = new EfFeedbackInboxStore(db);

        var first = await store.WriteAsync(
            Write(id, 1, note: "Called the site"), CancellationToken.None);
        Assert.Equal(FeedbackWriteOutcome.Succeeded, first.Outcome);
        Assert.Equal(2, first.Item!.Revision);

        var stale = await store.WriteAsync(
            Write(id, 1, note: "Refunded the customer", atUtc: WrittenAt.AddMinutes(1)), CancellationToken.None);
        Assert.Equal(FeedbackWriteOutcome.Conflict, stale.Outcome);
        Assert.Equal(CustomerFeedbackInboxPolicy.StaleRevisionRefusal, stale.Refusal);
        Assert.Equal(2, stale.Item!.Revision);
        Assert.Equal(["Called the site"], stale.Item.Notes.Select(note => note.Note));

        var reapplied = await store.WriteAsync(
            Write(id, 2, note: "Refunded the customer", atUtc: WrittenAt.AddMinutes(2)), CancellationToken.None);
        Assert.Equal(FeedbackWriteOutcome.Succeeded, reapplied.Outcome);
        Assert.Equal(
            ["Called the site", "Refunded the customer"],
            reapplied.Item!.Notes.Select(note => note.Note));
        Assert.Equal(3, reapplied.Item.Revision);

        // The stored rows say the same thing, with the author's membership recorded on each.
        await using var reader = TestAppDbContext.For(options, BusinessA);
        var notes = await reader.CustomerFeedbackNotes.AsNoTracking().OrderBy(note => note.Id).ToListAsync();
        Assert.Equal(2, notes.Count);
        Assert.All(notes, note => Assert.Equal(BusinessA, note.BusinessId));
        Assert.All(notes, note => Assert.Equal(Author().ObjectId, note.AuthorObjectId));
        Assert.All(notes, note => Assert.Equal(Author().DirectoryTenantId, note.AuthorDirectoryTenantId));
        Assert.Equal([WrittenAt, WrittenAt.AddMinutes(2)], notes.Select(note => note.CreatedAtUtc));
    }

    /// <summary>
    /// A stale status change is refused on the same terms and leaves the stored status exactly as the
    /// colleague who got there first set it.
    /// </summary>
    [Fact]
    public async Task A_stale_status_change_writes_nothing()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        var options = await CreateSqliteAsync(connection);
        var machine = await SeedMachineAsync(options, BusinessA, "Lobby");
        var id = await SeedFeedbackAsync(options, BusinessA, machine);

        await using var db = TestAppDbContext.For(options, BusinessA);
        var store = new EfFeedbackInboxStore(db);
        await store.WriteAsync(Write(id, 1, CustomerFeedbackStatus.InProgress), CancellationToken.None);

        var stale = await store.WriteAsync(Write(id, 1, CustomerFeedbackStatus.Resolved), CancellationToken.None);

        Assert.Equal(FeedbackWriteOutcome.Conflict, stale.Outcome);
        await using var reader = TestAppDbContext.For(options, BusinessA);
        var stored = await reader.CustomerFeedback.AsNoTracking().SingleAsync(row => row.Id == id);
        Assert.Equal((CustomerFeedbackStatus.InProgress, 2), (stored.Status, stored.Revision));
    }

    /// <summary>The note count on a list row is the item's own notes, not every note in the business.</summary>
    [Fact]
    public async Task A_list_row_counts_its_own_notes()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        var options = await CreateSqliteAsync(connection);
        var machine = await SeedMachineAsync(options, BusinessA, "Lobby");
        var noted = await SeedFeedbackAsync(options, BusinessA, machine, receivedAtUtc: Received.AddDays(1));
        await SeedFeedbackAsync(options, BusinessA, machine, receivedAtUtc: Received);

        await using var db = TestAppDbContext.For(options, BusinessA);
        var store = new EfFeedbackInboxStore(db);
        await store.WriteAsync(Write(noted, 1, note: "One"), CancellationToken.None);
        await store.WriteAsync(Write(noted, 2, note: "Two", atUtc: WrittenAt.AddMinutes(1)), CancellationToken.None);

        var page = await store.ListAsync(Filter(), CancellationToken.None);

        Assert.Equal([2, 0], page.Items.Select(item => item.NoteCount));
    }

    private static ActorIdentity Author()
    {
        Assert.True(ActorIdentity.TryCreate(
            "99999999-9999-9999-9999-999999999999", "11111111-1111-1111-1111-111111111111", out var actor));
        return actor!;
    }

    private static FeedbackInboxWrite Write(
        long id,
        int expectedRevision,
        CustomerFeedbackStatus? status = null,
        string? note = null,
        DateTime? atUtc = null) =>
        new(id, expectedRevision, status, note, Author(), atUtc ?? WrittenAt);

    private static FeedbackInboxFilter Filter(
        long? machineId = null,
        CustomerFeedbackCategory? category = null,
        CustomerFeedbackStatus? status = null,
        DateTime? from = null,
        DateTime? before = null,
        bool urgentOnly = false,
        int skip = 0,
        int take = 25) =>
        new(machineId, category, status, from, before, urgentOnly, skip, take);

    /// <summary>
    /// The same database over the same connection, with every read statement recorded - so "one
    /// statement" is an asserted fact rather than a reading of the adapter.
    /// </summary>
    private static DbContextOptions<AppDbContext> WithReadRecording(
        SqliteConnection connection, List<string> statements) =>
        new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite(connection)
            .AddInterceptors(new ReadRecordingInterceptor(statements))
            .Options;

    private static async Task<DbContextOptions<AppDbContext>> CreateSqliteAsync(SqliteConnection connection)
    {
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options;
        await using var setup = TestAppDbContext.Unrestricted(options);
        await setup.Database.EnsureCreatedAsync();
        setup.Businesses.Add(new Business { Id = BusinessA, Name = "Vending A", Status = BusinessStatus.Active, CreatedAtUtc = Received });
        setup.Businesses.Add(new Business { Id = BusinessB, Name = "Vending B", Status = BusinessStatus.Active, CreatedAtUtc = Received });
        await setup.SaveChangesAsync();
        return options;
    }

    private static async Task<long> SeedMachineAsync(
        DbContextOptions<AppDbContext> options, int businessId, string name)
    {
        await using var seed = TestAppDbContext.Unrestricted(options);
        var machine = new LocalMachine { BusinessId = businessId, Name = name, IsActive = true };
        seed.Machines.Add(machine);
        await seed.SaveChangesAsync();
        return machine.Id;
    }

    /// <summary>
    /// One submission exactly as the anonymous route of issue #1425 stores it: a link, then a
    /// feedback row that is <c>New</c> at revision 1 with no status instant.
    /// </summary>
    private static async Task<long> SeedFeedbackAsync(
        DbContextOptions<AppDbContext> options,
        int businessId,
        long machineId,
        CustomerFeedbackCategory category = CustomerFeedbackCategory.General,
        DateTime? receivedAtUtc = null,
        string message = "Nice machine",
        string? productName = null,
        string? replyEmail = null)
    {
        await using var seed = TestAppDbContext.Unrestricted(options);

        // A machine has at most one current link (the filtered unique index of issue #1411), so every
        // submission of one machine goes through the link it already has.
        var link = await seed.MachineFeedbackLinks.SingleOrDefaultAsync(
            candidate => candidate.MachineId == machineId && candidate.RetiredAtUtc == null);
        if (link is null)
        {
            var token = MachineFeedbackLinkPolicy.NewToken();
            link = new MachineFeedbackLink
            {
                BusinessId = businessId,
                MachineId = machineId,
                Token = token,
                TokenHash = MachineFeedbackLinkPolicy.HashToken(token),
                PublicLabel = "Lobby",
                IsEnabled = true,
                Revision = 1,
                CreatedAtUtc = Received,
                ChangedAtUtc = Received,
                ChangedByDirectoryTenantId = "99999999-9999-9999-9999-999999999999",
                ChangedByObjectId = "11111111-1111-1111-1111-111111111111",
            };
            seed.MachineFeedbackLinks.Add(link);
            await seed.SaveChangesAsync();
        }

        var item = new CustomerFeedbackItem
        {
            BusinessId = businessId,
            MachineId = machineId,
            LinkId = link.Id,
            ClientRequestId = Guid.NewGuid(),
            Category = category,
            Message = message,
            ProductName = productName,
            ReplyEmail = replyEmail,
            ReceivedAtUtc = receivedAtUtc ?? Received,
            Status = CustomerFeedbackStatus.New,
        };
        seed.CustomerFeedback.Add(item);
        await seed.SaveChangesAsync();
        return item.Id;
    }

    /// <summary>Records the text of every read statement a context makes.</summary>
    private sealed class ReadRecordingInterceptor : DbCommandInterceptor
    {
        private readonly List<string> _statements;

        public ReadRecordingInterceptor(List<string> statements) => _statements = statements;

        public override InterceptionResult<DbDataReader> ReaderExecuting(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<DbDataReader> result)
        {
            ArgumentNullException.ThrowIfNull(command);
            _statements.Add(command.CommandText);
            return base.ReaderExecuting(command, eventData, result);
        }

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(command);
            _statements.Add(command.CommandText);
            return base.ReaderExecutingAsync(command, eventData, result, cancellationToken);
        }
    }
}
