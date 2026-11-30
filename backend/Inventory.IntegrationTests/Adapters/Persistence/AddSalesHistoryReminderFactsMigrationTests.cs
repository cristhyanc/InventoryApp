using Inventory.Domain.Tenancy;
using Inventory.Infrastructure.Data;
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
}
