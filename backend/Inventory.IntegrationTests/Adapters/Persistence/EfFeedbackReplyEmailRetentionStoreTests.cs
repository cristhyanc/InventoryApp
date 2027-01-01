using Inventory.Domain.Feedback;
using Inventory.Domain.Machines;
using Inventory.Domain.Tenancy;
using Inventory.Infrastructure.Data;
using Inventory.Infrastructure.Models;
using Inventory.Infrastructure.Persistence;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace InventoryApi.Tests.Adapters.Persistence;

/// <summary>
/// Decision D6's erasing statement against the relational schema (issue #1434): which rows it clears,
/// which it leaves alone, what it leaves of the rows it does clear, and that it reaches no other
/// business.
///
/// <para>It runs over real SQLite rather than the InMemory provider because what is being asserted is
/// a statement - its predicate, its ordering, its bound and the one column it writes - and because the
/// write has to pass through the central ownership enforcer on a genuinely scoped context
/// (AGENTS.md § Tests required by change type). The scope used here is
/// <c>TestAppDbContext.For</c>, which is the same <c>Resolved</c> state the host's
/// <c>ResolveForHostedWork</c> publishes as far as the context, the query filters and the enforcer
/// are concerned.</para>
/// </summary>
public class EfFeedbackReplyEmailRetentionStoreTests
{
    private const int BusinessA = 1;
    private const int BusinessB = 2;

    private const string Address = "customer@example.com";

    /// <summary>The instant every case is swept at; the cutoff is 90 days before it.</summary>
    private static readonly DateTime Now = new(2027, 3, 20, 9, 41, 17, DateTimeKind.Utc);

    private static readonly DateTime Cutoff = CustomerFeedbackRetentionPolicy.ReplyEmailCutoffUtc(Now);

    private static readonly DateTime Received = new(2026, 12, 17, 1, 0, 0, DateTimeKind.Utc);

    /// <summary>
    /// The boundary, from both sides and in one database: 89 days and 23 hours after resolving keeps
    /// the address, exactly 90 days erases it, and longer ago than that erases it too.
    /// </summary>
    [Fact]
    public async Task The_ninety_day_boundary_decides_each_item()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        var options = await CreateSqliteAsync(connection);
        var source = await SeedMachineAsync(options, BusinessA);

        var keptByHours = await SeedFeedbackAsync(
            options, source, CustomerFeedbackStatus.Resolved,
            Now - TimeSpan.FromDays(89) - TimeSpan.FromHours(23));
        var onTheDay = await SeedFeedbackAsync(
            options, source, CustomerFeedbackStatus.Resolved, Now - TimeSpan.FromDays(90));
        var longPast = await SeedFeedbackAsync(
            options, source, CustomerFeedbackStatus.Resolved, Now - TimeSpan.FromDays(400));

        Assert.Equal(2, await EraseAsync(options, BusinessA));

        Assert.Equal(Address, await ReplyEmailAsync(options, keptByHours));
        Assert.Null(await ReplyEmailAsync(options, onTheDay));
        Assert.Null(await ReplyEmailAsync(options, longPast));
    }

    /// <summary>
    /// An item reopened before the 90 days keeps its address: a reopen clears the resolved instant
    /// (<see cref="CustomerFeedbackInboxPolicy.ResolvedAtFor"/>), so there is nothing due however long
    /// ago it was resolved before that.
    /// </summary>
    [Theory]
    [InlineData(CustomerFeedbackStatus.New)]
    [InlineData(CustomerFeedbackStatus.InProgress)]
    public async Task An_item_reopened_before_the_ninety_days_keeps_its_address(CustomerFeedbackStatus status)
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        var options = await CreateSqliteAsync(connection);
        var source = await SeedMachineAsync(options, BusinessA);

        var reopened = await SeedFeedbackAsync(options, source, status, resolvedAtUtc: null);

        Assert.Equal(0, await EraseAsync(options, BusinessA));
        Assert.Equal(Address, await ReplyEmailAsync(options, reopened));
    }

    /// <summary>
    /// A new item that has never been resolved is not due either, however long ago it arrived: the
    /// clock the rule counts from is the resolved instant, not the received one.
    /// </summary>
    [Fact]
    public async Task An_item_that_was_never_resolved_is_never_due()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        var options = await CreateSqliteAsync(connection);
        var source = await SeedMachineAsync(options, BusinessA);

        var never = await SeedFeedbackAsync(
            options, source, CustomerFeedbackStatus.New, resolvedAtUtc: null,
            receivedAtUtc: Now - TimeSpan.FromDays(500));

        Assert.Equal(0, await EraseAsync(options, BusinessA));
        Assert.Equal(Address, await ReplyEmailAsync(options, never));
    }

    /// <summary>
    /// The erasure clears one column and nothing else: the message, the rating, the selection code,
    /// the product name, the status, both instants, the notes beside it and - deliberately - the
    /// revision the operator inbox compares are all exactly as they were. Bumping the revision would
    /// refuse a colleague's in-flight note for a change no operator made.
    /// </summary>
    [Fact]
    public async Task Everything_but_the_address_is_kept_including_the_revision_and_the_notes()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        var options = await CreateSqliteAsync(connection);
        var source = await SeedMachineAsync(options, BusinessA);

        var id = await SeedFeedbackAsync(
            options, source, CustomerFeedbackStatus.Resolved, Now - TimeSpan.FromDays(120));

        await using (var seed = TestAppDbContext.For(options, BusinessA))
        {
            seed.CustomerFeedbackNotes.Add(new CustomerFeedbackNote
            {
                FeedbackId = id,
                Note = "Refunded in person.",
                AuthorDirectoryTenantId = "11111111-1111-1111-1111-111111111111",
                AuthorObjectId = "22222222-2222-2222-2222-222222222222",
                CreatedAtUtc = Received,
            });
            await seed.SaveChangesAsync();
        }

        Assert.Equal(1, await EraseAsync(options, BusinessA));

        await using var reader = TestAppDbContext.For(options, BusinessA);
        var row = await reader.CustomerFeedback.AsNoTracking().SingleAsync(item => item.Id == id);
        Assert.Null(row.ReplyEmail);
        Assert.Equal(
            ("Nice machine", 4, "A3", "Mango juice", CustomerFeedbackStatus.Resolved, 7),
            (row.Message, row.Rating, row.SelectionCode, row.ProductName, row.Status, row.Revision));
        Assert.Equal(Now - TimeSpan.FromDays(120), row.ResolvedAtUtc);
        Assert.Equal(Now - TimeSpan.FromDays(120), row.StatusChangedAtUtc);
        Assert.Equal(Received, row.ReceivedAtUtc);
        Assert.Single(await reader.CustomerFeedbackNotes.AsNoTracking().Where(note => note.FeedbackId == id).ToListAsync());
    }

    /// <summary>
    /// Each business is erased only in its own scope. Sweeping A leaves B's due address exactly where
    /// it was; B's own sweep then erases it. The statement carries no business predicate at all - the
    /// central query filter is what confines it, which is the whole tenancy claim of this change.
    /// </summary>
    [Fact]
    public async Task Each_business_is_erased_only_in_its_own_scope()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        var options = await CreateSqliteAsync(connection);

        var a = await SeedFeedbackAsync(
            options, await SeedMachineAsync(options, BusinessA),
            CustomerFeedbackStatus.Resolved, Now - TimeSpan.FromDays(120));
        var b = await SeedFeedbackAsync(
            options, await SeedMachineAsync(options, BusinessB),
            CustomerFeedbackStatus.Resolved, Now - TimeSpan.FromDays(120));

        Assert.Equal(1, await EraseAsync(options, BusinessA));
        Assert.Null(await ReplyEmailAsync(options, a));
        Assert.Equal(Address, await ReplyEmailAsync(options, b));

        Assert.Equal(1, await EraseAsync(options, BusinessB));
        Assert.Null(await ReplyEmailAsync(options, b));
    }

    /// <summary>
    /// A denied scope erases nothing at all: the central filter matches no feedback row, so the
    /// statement finds none. There is no lease on this path and nothing that could open one.
    /// </summary>
    [Fact]
    public async Task A_denied_scope_erases_nothing()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        var options = await CreateSqliteAsync(connection);
        var id = await SeedFeedbackAsync(
            options, await SeedMachineAsync(options, BusinessA),
            CustomerFeedbackStatus.Resolved, Now - TimeSpan.FromDays(120));

        await using (var denied = TestAppDbContext.Denied(options))
        {
            Assert.Equal(
                0,
                await new EfFeedbackReplyEmailRetentionStore(denied).EraseRepliesResolvedOnOrBeforeAsync(
                    Cutoff, CustomerFeedbackRetentionPolicy.EraseBatchRows, CancellationToken.None));
        }

        Assert.Equal(Address, await ReplyEmailAsync(options, id));
    }

    /// <summary>
    /// A second sweep erases nothing: an item with no address is not due, so erasing is idempotent and
    /// a restart mid-sweep costs nothing but the work already done.
    /// </summary>
    [Fact]
    public async Task A_second_sweep_erases_nothing()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        var options = await CreateSqliteAsync(connection);
        var id = await SeedFeedbackAsync(
            options, await SeedMachineAsync(options, BusinessA),
            CustomerFeedbackStatus.Resolved, Now - TimeSpan.FromDays(120));

        Assert.Equal(1, await EraseAsync(options, BusinessA));
        Assert.Equal(0, await EraseAsync(options, BusinessA));
        Assert.Null(await ReplyEmailAsync(options, id));
    }

    /// <summary>
    /// Reopening an item after its address was erased brings nothing back: the column is already
    /// <c>null</c> and no status change writes one.
    /// </summary>
    [Fact]
    public async Task Reopening_after_the_erasure_does_not_bring_the_address_back()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        var options = await CreateSqliteAsync(connection);
        var id = await SeedFeedbackAsync(
            options, await SeedMachineAsync(options, BusinessA),
            CustomerFeedbackStatus.Resolved, Now - TimeSpan.FromDays(120));

        Assert.Equal(1, await EraseAsync(options, BusinessA));

        await using (var reopen = TestAppDbContext.For(options, BusinessA))
        {
            var row = await reopen.CustomerFeedback.SingleAsync(item => item.Id == id);
            row.Status = CustomerFeedbackStatus.InProgress;
            row.ResolvedAtUtc = CustomerFeedbackInboxPolicy.ResolvedAtFor(
                CustomerFeedbackStatus.InProgress, row.ResolvedAtUtc, Now);
            await reopen.SaveChangesAsync();
        }

        Assert.Null(await ReplyEmailAsync(options, id));
    }

    /// <summary>
    /// A step erases at most the bound it was given, oldest resolved first, so a business holding more
    /// than one step's worth is erased in repeatable slices rather than in whatever order SQLite
    /// produces - and the longest-held addresses go first.
    /// </summary>
    [Fact]
    public async Task A_step_erases_at_most_its_bound_oldest_first()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        var options = await CreateSqliteAsync(connection);
        var source = await SeedMachineAsync(options, BusinessA);

        var oldest = await SeedFeedbackAsync(
            options, source, CustomerFeedbackStatus.Resolved, Now - TimeSpan.FromDays(300));
        var middle = await SeedFeedbackAsync(
            options, source, CustomerFeedbackStatus.Resolved, Now - TimeSpan.FromDays(200));
        var newest = await SeedFeedbackAsync(
            options, source, CustomerFeedbackStatus.Resolved, Now - TimeSpan.FromDays(100));

        await using (var db = TestAppDbContext.For(options, BusinessA))
        {
            var store = new EfFeedbackReplyEmailRetentionStore(db);
            Assert.Equal(2, await store.EraseRepliesResolvedOnOrBeforeAsync(Cutoff, 2, CancellationToken.None));
        }

        Assert.Null(await ReplyEmailAsync(options, oldest));
        Assert.Null(await ReplyEmailAsync(options, middle));
        Assert.Equal(Address, await ReplyEmailAsync(options, newest));

        Assert.Equal(1, await EraseAsync(options, BusinessA));
        Assert.Null(await ReplyEmailAsync(options, newest));
    }

    /// <summary>
    /// A bound of zero or less erases nothing and makes no statement at all, which is what keeps a
    /// miscalculated bound from becoming an unbounded one.
    /// </summary>
    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public async Task A_bound_of_zero_or_less_erases_nothing(int maxRows)
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        var options = await CreateSqliteAsync(connection);
        var id = await SeedFeedbackAsync(
            options, await SeedMachineAsync(options, BusinessA),
            CustomerFeedbackStatus.Resolved, Now - TimeSpan.FromDays(120));

        await using (var db = TestAppDbContext.For(options, BusinessA))
        {
            Assert.Equal(
                0,
                await new EfFeedbackReplyEmailRetentionStore(db).EraseRepliesResolvedOnOrBeforeAsync(
                    Cutoff, maxRows, CancellationToken.None));
        }

        Assert.Equal(Address, await ReplyEmailAsync(options, id));
    }

    /// <summary>An item that never carried an address is not due and is left alone.</summary>
    [Fact]
    public async Task An_item_with_no_address_is_not_counted()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        var options = await CreateSqliteAsync(connection);
        await SeedFeedbackAsync(
            options, await SeedMachineAsync(options, BusinessA),
            CustomerFeedbackStatus.Resolved, Now - TimeSpan.FromDays(120), replyEmail: null);

        Assert.Equal(0, await EraseAsync(options, BusinessA));
    }

    private static async Task<int> EraseAsync(DbContextOptions<AppDbContext> options, int businessId)
    {
        await using var db = TestAppDbContext.For(options, businessId);
        return await new EfFeedbackReplyEmailRetentionStore(db).EraseRepliesResolvedOnOrBeforeAsync(
            Cutoff, CustomerFeedbackRetentionPolicy.EraseBatchRows, CancellationToken.None);
    }

    private static async Task<string?> ReplyEmailAsync(DbContextOptions<AppDbContext> options, long feedbackId)
    {
        await using var reader = TestAppDbContext.Unrestricted(options);
        return (await reader.CustomerFeedback.AsNoTracking().SingleAsync(item => item.Id == feedbackId)).ReplyEmail;
    }

    private static async Task<DbContextOptions<AppDbContext>> CreateSqliteAsync(SqliteConnection connection)
    {
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options;
        await using var setup = TestAppDbContext.Unrestricted(options);
        await setup.Database.EnsureCreatedAsync();
        setup.Businesses.Add(new Business
        {
            Id = BusinessA,
            Name = "Vending A",
            Status = BusinessStatus.Active,
            CreatedAtUtc = Received,
        });
        setup.Businesses.Add(new Business
        {
            Id = BusinessB,
            Name = "Vending B",
            Status = BusinessStatus.Active,
            CreatedAtUtc = Received,
        });
        await setup.SaveChangesAsync();
        return options;
    }

    /// <summary>
    /// One machine of the business and the one feedback link a machine may have, which every
    /// submission below is stored against.
    /// </summary>
    private static async Task<FeedbackSource> SeedMachineAsync(
        DbContextOptions<AppDbContext> options, int businessId)
    {
        await using var seed = TestAppDbContext.For(options, businessId);
        var machine = new LocalMachine { Name = "Lobby", IsActive = true };
        seed.Machines.Add(machine);
        await seed.SaveChangesAsync();

        var token = MachineFeedbackLinkPolicy.NewToken();
        var link = new MachineFeedbackLink
        {
            MachineId = machine.Id,
            Token = token,
            TokenHash = MachineFeedbackLinkPolicy.HashToken(token),
            PublicLabel = "Lobby",
            IsEnabled = true,
            Revision = 1,
            CreatedAtUtc = Received,
            ChangedAtUtc = Received,
            ChangedByDirectoryTenantId = "11111111-1111-1111-1111-111111111111",
            ChangedByObjectId = "22222222-2222-2222-2222-222222222222",
        };
        seed.MachineFeedbackLinks.Add(link);
        await seed.SaveChangesAsync();

        return new FeedbackSource(businessId, machine.Id, link.Id);
    }

    /// <summary>The machine and link one business's seeded submissions all belong to.</summary>
    private sealed record FeedbackSource(int BusinessId, long MachineId, int LinkId);

    /// <summary>
    /// One stored submission, with every optional value filled in so the "nothing else is touched"
    /// assertion has something to be about, and with a revision of 7 so a bump would be visible.
    /// </summary>
    private static async Task<long> SeedFeedbackAsync(
        DbContextOptions<AppDbContext> options,
        FeedbackSource source,
        CustomerFeedbackStatus status,
        DateTime? resolvedAtUtc,
        DateTime? receivedAtUtc = null,
        string? replyEmail = Address)
    {
        ArgumentNullException.ThrowIfNull(source);

        await using var seed = TestAppDbContext.For(options, source.BusinessId);

        var feedback = new CustomerFeedbackItem
        {
            MachineId = source.MachineId,
            LinkId = source.LinkId,
            ClientRequestId = Guid.NewGuid(),
            Category = CustomerFeedbackCategory.ProductSuggestion,
            Message = "Nice machine",
            Rating = 4,
            SelectionCode = "A3",
            ProductName = "Mango juice",
            ReplyEmail = replyEmail,
            ReceivedAtUtc = receivedAtUtc ?? Received,
            Status = status,
            ResolvedAtUtc = resolvedAtUtc,
            StatusChangedAtUtc = resolvedAtUtc,
            Revision = 7,
        };
        seed.CustomerFeedback.Add(feedback);
        await seed.SaveChangesAsync();
        return feedback.Id;
    }
}
