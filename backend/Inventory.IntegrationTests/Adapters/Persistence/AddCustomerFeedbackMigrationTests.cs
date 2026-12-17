using Inventory.Infrastructure.Data;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Xunit;

namespace InventoryApi.Tests.Adapters.Persistence;

/// <summary>
/// The upgrade that adds customer feedback (issue #1425): one new, empty table with its indexes,
/// every existing machine and feedback link untouched, a fresh database migrating straight through,
/// and a rollback that drops only the new table.
/// </summary>
public class AddCustomerFeedbackMigrationTests
{
    private const string PreviousMigration = "20261215114711_AddMachineFeedbackLinks";
    private const string TargetMigration = "20261217013352_AddCustomerFeedback";

    private const string FeedbackTable = "CustomerFeedback";

    private static async Task<DbContextOptions<AppDbContext>> PreviousSchemaAsync(SqliteConnection connection)
    {
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options;
        await MigrateAsync(options, PreviousMigration);
        await using var seed = connection.CreateCommand();
        seed.CommandText = """
            INSERT INTO Businesses (Id, Name, Status, CreatedAtUtc, TimeZoneId)
                VALUES (1, 'Vending Co', 20, '2026-01-01 00:00:00', 'Australia/Sydney');
            INSERT INTO Machines (Id, BusinessId, Name, IsActive) VALUES (10, 1, 'Lobby', 1);
            INSERT INTO MachineFeedbackLinks
                (Id, BusinessId, MachineId, Token, TokenHash, PublicLabel, IsEnabled, Revision,
                 CreatedAtUtc, ChangedAtUtc, ChangedByDirectoryTenantId, ChangedByObjectId)
                VALUES (5, 1, 10, 'tok', 'hash', 'Lobby', 1, 1, '2026-12-15 01:00:00', '2026-12-15 01:00:00', 't', 'o');
            """;
        await seed.ExecuteNonQueryAsync();
        return options;
    }

    private static async Task MigrateAsync(DbContextOptions<AppDbContext> options, string? target = null)
    {
        await using var db = TestAppDbContext.Unrestricted(options);
        await db.GetService<IMigrator>().MigrateAsync(target);
    }

    [Fact]
    public async Task The_upgrade_adds_an_empty_feedback_table_and_preserves_machines_and_links()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        var options = await PreviousSchemaAsync(connection);
        var tablesBefore = await MigrationSchemaProbe.TableNamesAsync(connection);
        Assert.DoesNotContain(FeedbackTable, tablesBefore);

        await MigrateAsync(options, TargetMigration);

        Assert.Equal(
            tablesBefore.Append(FeedbackTable).Order(),
            (await MigrationSchemaProbe.TableNamesAsync(connection)).Order());
        Assert.Equal(
            [
                "IX_CustomerFeedback_BusinessId",
                "IX_CustomerFeedback_BusinessId_LinkId_ClientRequestId",
                "IX_CustomerFeedback_BusinessId_MachineId_ReceivedAtUtc",
                "IX_CustomerFeedback_BusinessId_Status_ReceivedAtUtc",
                "IX_CustomerFeedback_LinkId",
            ],
            (await MigrationSchemaProbe.IndexNamesAsync(connection, FeedbackTable)).Order());
        Assert.Equal(0L, await MigrationSchemaProbe.RowCountAsync(connection, FeedbackTable));
        Assert.Equal(1L, await MigrationSchemaProbe.RowCountAsync(connection, "Machines"));
        Assert.Equal(1L, await MigrationSchemaProbe.RowCountAsync(connection, "MachineFeedbackLinks"));
    }

    [Fact]
    public async Task A_fresh_database_migrates_through_to_the_current_model()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options;

        await MigrateAsync(options);

        await using var db = TestAppDbContext.Unrestricted(options);
        Assert.Empty(await db.Database.GetPendingMigrationsAsync());
        Assert.Contains(TargetMigration, await db.Database.GetAppliedMigrationsAsync());
        Assert.Empty(await db.CustomerFeedback.ToListAsync());
    }

    [Fact]
    public async Task Rolling_the_migration_back_drops_only_the_feedback_table()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        var options = await PreviousSchemaAsync(connection);
        var tablesBefore = await MigrationSchemaProbe.TableNamesAsync(connection);

        await MigrateAsync(options, TargetMigration);
        await MigrateAsync(options, PreviousMigration);

        Assert.Equal(tablesBefore.Order(), (await MigrationSchemaProbe.TableNamesAsync(connection)).Order());
        Assert.Equal(1L, await MigrationSchemaProbe.RowCountAsync(connection, "MachineFeedbackLinks"));
    }
}
