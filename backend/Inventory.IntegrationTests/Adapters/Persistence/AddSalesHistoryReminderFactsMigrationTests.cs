using Inventory.Application.Imports;
using Inventory.Domain.Nayax;
using Inventory.Domain.Tenancy;
using Inventory.Infrastructure.Data;
using Inventory.Infrastructure.Persistence;
using InventoryApi.Tests.Application.Nayax;
using InventoryApi.Tests.Application.Subscriptions;
using InventoryApi.Tests.Application.Time;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Xunit;

namespace InventoryApi.Tests.Adapters.Persistence;

/// <summary>
/// Upgrade test for <c>AddSalesHistoryReminderFacts</c> (issue #1354). The migration is additive: it
/// adds six nullable columns to <c>Businesses</c> and nothing else, and it backfills nothing - so a
/// business that already imported its sales file before this release reads both facts as not
/// recorded, sees the reminder once and can dismiss it, which is what the issue decided.
/// </summary>
public class AddSalesHistoryReminderFactsMigrationTests
{
    private const string PreviousMigration = "20261123120000_AddNayaxSalesDateRangeIndex";
    private const string TargetMigration = "AddSalesHistoryReminderFacts";

    private static readonly string[] NewColumns =
    [
        "FirstSalesImportAtUtc",
        "FirstSalesImportByDirectoryTenantId",
        "FirstSalesImportByObjectId",
        "SalesImportReminderDismissedAtUtc",
        "SalesImportReminderDismissedByDirectoryTenantId",
        "SalesImportReminderDismissedByObjectId",
    ];

    [Fact]
    public async Task Migration_adds_six_empty_facts_and_preserves_every_business()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options;

        await using (var before = TestAppDbContext.Unrestricted(options))
        {
            await before.GetService<IMigrator>().MigrateAsync(PreviousMigration);

            var columns = await MigrationSchemaProbe.ColumnNamesAsync(connection, "Businesses");
            Assert.All(NewColumns, column => Assert.DoesNotContain(column, columns));

            await using var seed = connection.CreateCommand();
            seed.CommandText = """
                INSERT INTO Businesses (Name, TimeZoneId, Status, CreatedAtUtc)
                    VALUES ('Vending Co', 'Australia/Sydney', 20, '2026-02-10 04:00:00');
                INSERT INTO Businesses (Name, TimeZoneId, Status, CreatedAtUtc)
                    VALUES ('Coastal Vending', 'Australia/Brisbane', 10, '2026-09-01 06:00:00');
                """;
            await seed.ExecuteNonQueryAsync();
        }

        await using (var after = TestAppDbContext.Unrestricted(options))
        {
            await after.GetService<IMigrator>().MigrateAsync(TargetMigration);

            var columns = await MigrationSchemaProbe.ColumnNamesAsync(connection, "Businesses");
            Assert.All(NewColumns, column => Assert.Contains(column, columns));

            var businesses = await after.Businesses
                .AsNoTracking()
                .OrderBy(business => business.Id)
                .Select(business => new
                {
                    business.Name,
                    business.Status,
                    business.TimeZoneId,
                    business.FirstSalesImportAtUtc,
                    business.FirstSalesImportByObjectId,
                    business.SalesImportReminderDismissedAtUtc,
                    business.SalesImportReminderDismissedByObjectId,
                })
                .ToListAsync();

            Assert.Equal(["Vending Co", "Coastal Vending"], businesses.Select(business => business.Name));
            Assert.Equal(BusinessStatus.Active, businesses[0].Status);
            Assert.Equal("Australia/Brisbane", businesses[1].TimeZoneId);

            // Nothing is backfilled: no business is credited with an import or a dismissal.
            Assert.All(businesses, business =>
            {
                Assert.Null(business.FirstSalesImportAtUtc);
                Assert.Null(business.FirstSalesImportByObjectId);
                Assert.Null(business.SalesImportReminderDismissedAtUtc);
                Assert.Null(business.SalesImportReminderDismissedByObjectId);
            });

            Assert.DoesNotContain(
                "FirstSalesImportAtUtc",
                await MigrationSchemaProbe.ColumnNamesAsync(connection, "BusinessMemberships"));
        }
    }

    /// <summary><c>Down</c> drops the six columns again, so a rolled-back release leaves the schema it started from.</summary>
    [Fact]
    public async Task Down_removes_the_six_columns()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options;

        await using var db = TestAppDbContext.Unrestricted(options);
        await db.GetService<IMigrator>().MigrateAsync(TargetMigration);
        await MigrationBusinessSeed.InsertAsync(
            connection, 1, "Vending Co", BusinessStatus.Active, new DateTime(2026, 2, 10, 4, 0, 0, DateTimeKind.Utc));

        await db.GetService<IMigrator>().MigrateAsync(PreviousMigration);

        var columns = await MigrationSchemaProbe.ColumnNamesAsync(connection, "Businesses");
        Assert.All(NewColumns, column => Assert.DoesNotContain(column, columns));
        Assert.Equal(1L, await MigrationSchemaProbe.RowCountAsync(connection, "Businesses"));
    }

    /// <summary>
    /// No backfill through the back door: a business that finished a background history import
    /// before the upgrade - Completed, rows created, a readable submitter, no pending cost work - is
    /// not credited with a first import afterwards. Its job arrives with
    /// <c>CreditsFirstSalesImport</c> false; a reminder read, a drain and a direct settlement each
    /// leave all of the new business columns empty, and the reminder stays eligible.
    /// </summary>
    [Fact]
    public async Task A_history_job_completed_before_the_upgrade_is_never_credited_afterwards()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options;

        await using (var before = TestAppDbContext.Unrestricted(options))
        {
            await before.GetService<IMigrator>().MigrateAsync(PreviousMigration);
            await MigrationBusinessSeed.InsertAsync(
                connection, 1, "Vending Co", BusinessStatus.Active, new DateTime(2026, 2, 10, 4, 0, 0, DateTimeKind.Utc));

            await using var seed = connection.CreateCommand();
            seed.CommandText = """
                INSERT INTO NayaxSalesHistoryImportJobs
                    (BusinessId, FileName, UploadedByDirectoryTenantId, UploadedByObjectId, UploadedAtUtc,
                     State, Attempts, TotalRows, RowsRead, Created, Updated, Skipped, Invalid,
                     KeptStoredValues, FinishedAtUtc)
                VALUES
                    (1, 'history.csv', 'bbbbbbbb-0000-0000-0000-000000000001',
                     'aaaaaaaa-0000-0000-0000-000000000001', '2026-11-01 01:00:00',
                     2, 1, 120, 120, 100, 20, 0, 0, 0, '2026-11-01 01:05:00');
                """;
            await seed.ExecuteNonQueryAsync();
        }

        await using (var after = TestAppDbContext.Unrestricted(options))
            await after.GetService<IMigrator>().MigrateAsync(TargetMigration);

        Assert.Contains(
            "CreditsFirstSalesImport",
            await MigrationSchemaProbe.ColumnNamesAsync(connection, "NayaxSalesHistoryImportJobs"));
        await using (var check = connection.CreateCommand())
        {
            check.CommandText = "SELECT CreditsFirstSalesImport FROM NayaxSalesHistoryImportJobs;";
            Assert.Equal(0L, await check.ExecuteScalarAsync());
        }

        var clock = new FakeClock(new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc));

        await using (var db = TestAppDbContext.For(options, 1))
        {
            var state = await new GetSalesHistoryReminder(
                    new EfSalesHistoryReminderStore(db),
                    new FakeNayaxConnectionStore("operator-1", "token", NayaxConnectionStatus.Ready),
                    TestCurrentPlan.Unrestricted(),
                    clock)
                .Handle(CancellationToken.None);

            Assert.True(state.Shown);
            Assert.Null(state.FirstSalesImportAtUtc);
            Assert.Null(state.FirstSalesImportBy);
        }

        await using (var db = TestAppDbContext.For(options, 1))
        {
            var rebuild = TestCostingUseCases.Rebuild(db);
            await new EfLatestNayaxSalesStore(
                    db, TestCostingUseCases.CostSale(db, rebuild), rebuild, new EfNayaxProductLinkStore(db), clock)
                .RebuildInventoryCostsAsync(CancellationToken.None);

            Assert.False(await new EfSalesHistoryReminderStore(db)
                .SettleCompletedHistoryImportAsync(clock.UtcNow, CancellationToken.None));
        }

        await using (var read = TestAppDbContext.Unrestricted(options))
        {
            var business = await read.Businesses
                .AsNoTracking()
                .Select(row => new
                {
                    row.FirstSalesImportAtUtc,
                    row.FirstSalesImportByDirectoryTenantId,
                    row.FirstSalesImportByObjectId,
                    row.SalesImportReminderDismissedAtUtc,
                    row.SalesImportReminderDismissedByDirectoryTenantId,
                    row.SalesImportReminderDismissedByObjectId,
                })
                .SingleAsync();

            Assert.Null(business.FirstSalesImportAtUtc);
            Assert.Null(business.FirstSalesImportByDirectoryTenantId);
            Assert.Null(business.FirstSalesImportByObjectId);
            Assert.Null(business.SalesImportReminderDismissedAtUtc);
            Assert.Null(business.SalesImportReminderDismissedByDirectoryTenantId);
            Assert.Null(business.SalesImportReminderDismissedByObjectId);
        }
    }
}
