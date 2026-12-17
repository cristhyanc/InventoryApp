using Inventory.Application.Feedback.Public;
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
/// The persistence of the anonymous feedback routes (issue #1425) and the bounds of the seventh
/// denied-scope write window, <c>AppDbContext.BeginCustomerFeedbackWrite</c>: one entity type,
/// inserts only, one business taken from the link row, only on a denied scope, never beside another
/// lease, and closed again after its one save.
/// </summary>
public class EfPublicFeedbackStoreTests
{
    private const int BusinessA = 1;
    private const int BusinessB = 2;

    private static readonly DateTime At = new(2026, 12, 17, 1, 0, 0, DateTimeKind.Utc);

    [Fact]
    public async Task A_submission_from_a_denied_scope_is_stored_in_the_links_business_and_stays_unreadable_there()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        var options = await CreateSqliteAsync(connection);
        var (link, token) = await SeedLinkAsync(options, BusinessB);

        await using (var db = TestAppDbContext.Denied(options))
        {
            var result = await new EfPublicFeedbackStore(db).SubmitAsync(
                MachineFeedbackLinkPolicy.HashToken(token), Record(), admitNew: true, CancellationToken.None);
            Assert.Equal(
                (PublicFeedbackStoreOutcome.Stored, (int?)link.Id, (int?)BusinessB),
                (result.Outcome, result.LinkId, result.BusinessId));

            // A lease grants a write, never a read: the denied scope reads no feedback afterwards.
            Assert.Empty(await db.CustomerFeedback.ToListAsync());
        }

        await using (var other = TestAppDbContext.For(options, BusinessA))
            Assert.Empty(await other.CustomerFeedback.ToListAsync());

        await using (var owner = TestAppDbContext.For(options, BusinessB))
        {
            var row = Assert.Single(await owner.CustomerFeedback.ToListAsync());
            Assert.Equal((BusinessB, link.MachineId, link.Id), (row.BusinessId, row.MachineId, row.LinkId));
        }
    }

    [Fact]
    public async Task A_retry_with_the_same_request_id_is_already_stored_and_writes_nothing()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        var options = await CreateSqliteAsync(connection);
        var (_, token) = await SeedLinkAsync(options, BusinessA);
        var record = Record();

        foreach (var expected in new[] { PublicFeedbackStoreOutcome.Stored, PublicFeedbackStoreOutcome.AlreadyStored })
        {
            await using var db = TestAppDbContext.Denied(options);
            var result = await new EfPublicFeedbackStore(db).SubmitAsync(
                MachineFeedbackLinkPolicy.HashToken(token), record, admitNew: true, CancellationToken.None);
            Assert.Equal(expected, result.Outcome);
        }

        await using var reader = TestAppDbContext.Unrestricted(options);
        Assert.Single(await reader.CustomerFeedback.ToListAsync());
    }

    /// <summary>
    /// With the caller's limits spent (<c>admitNew</c> false) a retry is still recognised by the same
    /// insert, a would-be new row is rolled back, and a token naming no usable link is answered as
    /// unavailable before any write lock is taken.
    /// </summary>
    [Fact]
    public async Task Without_admitting_new_rows_a_retry_is_recognised_and_a_new_row_is_rolled_back()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        var options = await CreateSqliteAsync(connection);
        var (link, token) = await SeedLinkAsync(options, BusinessA);
        var hash = MachineFeedbackLinkPolicy.HashToken(token);
        var stored = Record();

        await using (var db = TestAppDbContext.Denied(options))
            Assert.Equal(PublicFeedbackStoreOutcome.Stored, (await new EfPublicFeedbackStore(db).SubmitAsync(hash, stored, admitNew: true, CancellationToken.None)).Outcome);

        await using (var db = TestAppDbContext.Denied(options))
        {
            var store = new EfPublicFeedbackStore(db);

            var retry = await store.SubmitAsync(hash, stored, admitNew: false, CancellationToken.None);
            Assert.Equal(
                (PublicFeedbackStoreOutcome.AlreadyStored, (int?)link.Id, (int?)BusinessA),
                (retry.Outcome, retry.LinkId, retry.BusinessId));

            var fresh = await store.SubmitAsync(hash, Record(), admitNew: false, CancellationToken.None);
            Assert.Equal(
                (PublicFeedbackStoreOutcome.NotAdmitted, (int?)link.Id, (int?)BusinessA),
                (fresh.Outcome, fresh.LinkId, fresh.BusinessId));

            var unknown = await store.SubmitAsync(
                MachineFeedbackLinkPolicy.HashToken(MachineFeedbackLinkPolicy.NewToken()), Record(), admitNew: false, CancellationToken.None);
            Assert.Equal(PublicFeedbackStoreOutcome.Unavailable, unknown.Outcome);

            // The rolled-back insert left nothing tracked, so the context keeps working.
            Assert.Equal(
                PublicFeedbackStoreOutcome.Stored,
                (await store.SubmitAsync(hash, Record(), admitNew: true, CancellationToken.None)).Outcome);
        }

        await using var reader = TestAppDbContext.Unrestricted(options);
        var rows = await reader.CustomerFeedback.ToListAsync();
        Assert.Equal(2, rows.Count);
        Assert.Contains(rows, row => row.ClientRequestId == stored.ClientRequestId);
    }

    [Fact]
    public async Task A_retry_is_recognised_only_for_its_own_link()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        var options = await CreateSqliteAsync(connection);
        var (_, tokenA) = await SeedLinkAsync(options, BusinessA);
        var (_, tokenB) = await SeedLinkAsync(options, BusinessB);
        var record = Record();

        await using (var db = TestAppDbContext.Denied(options))
            await new EfPublicFeedbackStore(db).SubmitAsync(MachineFeedbackLinkPolicy.HashToken(tokenA), record, admitNew: true, CancellationToken.None);

        await using (var db = TestAppDbContext.Denied(options))
        {
            // The same request id under another business's link is not a retry of business A's row.
            var other = await new EfPublicFeedbackStore(db).SubmitAsync(
                MachineFeedbackLinkPolicy.HashToken(tokenB), record, admitNew: false, CancellationToken.None);
            Assert.Equal((PublicFeedbackStoreOutcome.NotAdmitted, (int?)BusinessB), (other.Outcome, other.BusinessId));
        }

        await using var reader = TestAppDbContext.Unrestricted(options);
        Assert.Equal(BusinessA, Assert.Single(await reader.CustomerFeedback.ToListAsync()).BusinessId);
    }

    [Fact]
    public async Task A_resolved_scope_cannot_open_the_window()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        var options = await CreateSqliteAsync(connection);
        var (_, token) = await SeedLinkAsync(options, BusinessA);

        await using (var db = TestAppDbContext.For(options, BusinessA))
        {
            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                new EfPublicFeedbackStore(db).SubmitAsync(
                    MachineFeedbackLinkPolicy.HashToken(token), Record(), admitNew: true, CancellationToken.None));
        }

        await using var reader = TestAppDbContext.Unrestricted(options);
        Assert.Empty(await reader.CustomerFeedback.ToListAsync());
    }

    /// <summary>
    /// While the window is open it unlocks nothing but new feedback rows: another tenant-owned row
    /// tracked beside the submission, or a change to the link the submission read, takes the whole
    /// save down and nothing is written.
    /// </summary>
    [Fact]
    public async Task Anything_else_tracked_beside_the_feedback_row_is_refused()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        var options = await CreateSqliteAsync(connection);
        var (link, token) = await SeedLinkAsync(options, BusinessA);

        await using (var db = TestAppDbContext.Denied(options))
        {
            db.Categories.Add(new Category { Name = "Snacks" });
            await Assert.ThrowsAsync<CrossBusinessAccessException>(() =>
                new EfPublicFeedbackStore(db).SubmitAsync(MachineFeedbackLinkPolicy.HashToken(token), Record(), admitNew: true, CancellationToken.None));
        }

        await using (var db = TestAppDbContext.Denied(options))
        {
            var tracked = await db.MachineFeedbackLinks.IgnoreQueryFilters().SingleAsync(row => row.Id == link.Id);
            tracked.PublicLabel = "Changed";
            await Assert.ThrowsAsync<CrossBusinessAccessException>(() =>
                new EfPublicFeedbackStore(db).SubmitAsync(MachineFeedbackLinkPolicy.HashToken(token), Record(), admitNew: true, CancellationToken.None));
        }

        await using var reader = TestAppDbContext.Unrestricted(options);
        Assert.Empty(await reader.CustomerFeedback.ToListAsync());
        Assert.Equal("Lobby", (await reader.MachineFeedbackLinks.SingleAsync(row => row.Id == link.Id)).PublicLabel);
    }

    /// <summary>
    /// The window is open for one <c>SaveChanges</c> and closes again: a tenant-owned write attempted
    /// on the same denied context afterwards - another feedback row included - is refused exactly as
    /// it is without a lease.
    /// </summary>
    [Fact]
    public async Task The_window_closes_again_after_its_one_save()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        var options = await CreateSqliteAsync(connection);
        var (link, token) = await SeedLinkAsync(options, BusinessA);

        await using var db = TestAppDbContext.Denied(options);
        await new EfPublicFeedbackStore(db).SubmitAsync(MachineFeedbackLinkPolicy.HashToken(token), Record(), admitNew: true, CancellationToken.None);

        db.CustomerFeedback.Add(Row(link));
        await Assert.ThrowsAsync<CrossBusinessAccessException>(() => db.SaveChangesAsync());
    }

    [Fact]
    public async Task The_lookup_reads_only_a_usable_link_and_fails_closed_on_a_hash_shared_by_two_businesses()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        var options = await CreateSqliteAsync(connection);
        var (_, token) = await SeedLinkAsync(options, BusinessA);
        var (_, shared) = await SeedLinkAsync(options, BusinessA);
        await SeedLinkAsync(options, BusinessB, token: shared);

        await using var db = TestAppDbContext.Denied(options);
        var store = new EfPublicFeedbackStore(db);
        Assert.Equal("Lobby", await store.FindPublicLabelAsync(MachineFeedbackLinkPolicy.HashToken(token), CancellationToken.None));
        Assert.Null(await store.FindPublicLabelAsync(MachineFeedbackLinkPolicy.HashToken(shared), CancellationToken.None));
        Assert.Equal(
            PublicFeedbackStoreOutcome.Unavailable,
            (await store.SubmitAsync(MachineFeedbackLinkPolicy.HashToken(shared), Record(), admitNew: true, CancellationToken.None)).Outcome);
    }

    private static PublicFeedbackRecord Record() =>
        new(Guid.NewGuid(), new ValidCustomerFeedback(CustomerFeedbackCategory.General, "Nice machine", null, null, null, null), At);

    private static CustomerFeedbackItem Row(MachineFeedbackLink link) => new()
    {
        MachineId = link.MachineId,
        LinkId = link.Id,
        ClientRequestId = Guid.NewGuid(),
        Category = CustomerFeedbackCategory.General,
        Message = "Hello",
        ReceivedAtUtc = At,
        Status = CustomerFeedbackStatus.New,
    };

    private static async Task<DbContextOptions<AppDbContext>> CreateSqliteAsync(SqliteConnection connection)
    {
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options;
        await using var setup = TestAppDbContext.Unrestricted(options);
        await setup.Database.EnsureCreatedAsync();
        setup.Businesses.Add(new Business { Id = BusinessA, Name = "Vending A", Status = BusinessStatus.Active, CreatedAtUtc = At });
        setup.Businesses.Add(new Business { Id = BusinessB, Name = "Vending B", Status = BusinessStatus.Active, CreatedAtUtc = At });
        await setup.SaveChangesAsync();
        return options;
    }

    private static async Task<(MachineFeedbackLink Link, string Token)> SeedLinkAsync(
        DbContextOptions<AppDbContext> options, int businessId, string? token = null)
    {
        await using var seed = TestAppDbContext.Unrestricted(options);
        var machine = new LocalMachine { BusinessId = businessId, Name = "Lobby", IsActive = true };
        seed.Machines.Add(machine);
        await seed.SaveChangesAsync();

        token ??= MachineFeedbackLinkPolicy.NewToken();
        var link = new MachineFeedbackLink
        {
            BusinessId = businessId,
            MachineId = machine.Id,
            Token = token,
            TokenHash = MachineFeedbackLinkPolicy.HashToken(token),
            PublicLabel = "Lobby",
            IsEnabled = true,
            Revision = 1,
            CreatedAtUtc = At,
            ChangedAtUtc = At,
            ChangedByDirectoryTenantId = "11111111-1111-1111-1111-111111111111",
            ChangedByObjectId = "22222222-2222-2222-2222-222222222222",
        };
        seed.MachineFeedbackLinks.Add(link);
        await seed.SaveChangesAsync();
        return (link, token);
    }
}
