using Inventory.Application.Machines.FeedbackLinks;
using Inventory.Domain.Machines;
using Inventory.Domain.Tenancy;
using Inventory.Infrastructure.Data;
using Inventory.Infrastructure.Persistence;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Xunit;

namespace InventoryApi.Tests.Adapters.Persistence;

/// <summary>
/// The upgrade that adds the customer feedback links (issue #1411): one new, empty table with its
/// indexes, every existing machine untouched and starting with no link, a link writable against a
/// machine that predates the upgrade, and a rollback that drops only the new table.
/// </summary>
public class AddMachineFeedbackLinksMigrationTests
{
    private const string PreviousMigration = "20261130004513_AddSalesHistoryReminderFacts";
    private const string TargetMigration = "20261215114711_AddMachineFeedbackLinks";

    private const string LinkTable = "MachineFeedbackLinks";

    private const int BusinessId = 1;
    private const int OtherBusinessId = 2;

    private static async Task<DbContextOptions<AppDbContext>> PreviousSchemaAsync(SqliteConnection connection)
    {
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options;
        await using var before = TestAppDbContext.Unrestricted(options);
        await before.GetService<IMigrator>().MigrateAsync(PreviousMigration);
        await SeedPreviousSchemaAsync(connection);
        return options;
    }

    private static async Task MigrateAsync(DbContextOptions<AppDbContext> options, string target)
    {
        await using var db = TestAppDbContext.Unrestricted(options);
        await db.GetService<IMigrator>().MigrateAsync(target);
    }

    [Fact]
    public async Task The_upgrade_adds_an_empty_link_table_and_preserves_every_machine()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        var options = await PreviousSchemaAsync(connection);
        var tablesBefore = await MigrationSchemaProbe.TableNamesAsync(connection);
        Assert.DoesNotContain(LinkTable, tablesBefore);

        await MigrateAsync(options, TargetMigration);

        Assert.Equal(
            tablesBefore.Append(LinkTable).Order(),
            (await MigrationSchemaProbe.TableNamesAsync(connection)).Order());
        Assert.Equal(
            ["IX_MachineFeedbackLinks_BusinessId", "IX_MachineFeedbackLinks_BusinessId_MachineId", "IX_MachineFeedbackLinks_BusinessId_TokenHash"],
            (await MigrationSchemaProbe.IndexNamesAsync(connection, LinkTable)).Order());
        Assert.Equal(0L, await MigrationSchemaProbe.RowCountAsync(connection, LinkTable));

        await using var after = TestAppDbContext.Unrestricted(options);
        var machines = await after.Machines.AsNoTracking().OrderBy(machine => machine.Id)
            .Select(machine => new { machine.Id, machine.BusinessId, machine.Name, machine.IsActive })
            .ToListAsync();
        Assert.Equal(
            [(10L, BusinessId, "Lobby", true), (11L, BusinessId, "Old one", false), (20L, OtherBusinessId, "Gym", true)],
            machines.Select(machine => (machine.Id, machine.BusinessId, machine.Name, machine.IsActive)));
    }

    [Fact]
    public async Task A_link_can_be_turned_on_for_a_machine_that_predates_the_upgrade()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        var options = await PreviousSchemaAsync(connection);
        await MigrateAsync(options, TargetMigration);

        Assert.True(ActorIdentity.TryCreate(
            "11111111-1111-1111-1111-111111111111", "22222222-2222-2222-2222-222222222222", out var actor));

        await using (var db = TestAppDbContext.For(options, BusinessId))
        {
            var view = await new EfMachineFeedbackLinkStore(db).GetAsync(10, CancellationToken.None);
            Assert.Equal(MachineFeedbackLinkState.None, view!.State);

            var attempt = await new EfMachineFeedbackLinkStore(db).WriteAsync(
                new MachineFeedbackLinkWrite(
                    10,
                    MachineFeedbackLinkChange.Enabled,
                    null,
                    "Lobby",
                    MachineFeedbackLinkPolicy.NewToken(),
                    actor!,
                    new DateTime(2026, 12, 15, 1, 0, 0, DateTimeKind.Utc)),
                CancellationToken.None);
            Assert.Equal(MachineFeedbackLinkWriteOutcome.Succeeded, attempt.Outcome);
        }

        await using (var other = TestAppDbContext.For(options, OtherBusinessId))
            Assert.Empty(await other.MachineFeedbackLinks.AsNoTracking().ToListAsync());
    }

    [Fact]
    public async Task Rolling_the_migration_back_drops_only_the_link_table()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        var options = await PreviousSchemaAsync(connection);
        var tablesBefore = await MigrationSchemaProbe.TableNamesAsync(connection);

        await MigrateAsync(options, TargetMigration);
        await MigrateAsync(options, PreviousMigration);

        Assert.Equal(tablesBefore.Order(), (await MigrationSchemaProbe.TableNamesAsync(connection)).Order());
        Assert.Equal(3L, await MigrationSchemaProbe.RowCountAsync(connection, "Machines"));
    }

    /// <summary>
    /// Two businesses and three machines, one of them inactive. Written as SQL, because the model
    /// describes the schema after the migration and this seed has to fit the schema before it.
    /// </summary>
    private static async Task SeedPreviousSchemaAsync(SqliteConnection connection)
    {
        await using var seed = connection.CreateCommand();
        seed.CommandText = $"""
            INSERT INTO Businesses (Id, Name, Status, CreatedAtUtc, TimeZoneId)
                VALUES ({BusinessId}, 'Vending Co', 20, '2026-01-01 00:00:00', 'Australia/Sydney');
            INSERT INTO Businesses (Id, Name, Status, CreatedAtUtc, TimeZoneId)
                VALUES ({OtherBusinessId}, 'Second Vending Co', 20, '2026-02-01 00:00:00', 'Australia/Brisbane');

            INSERT INTO Machines (Id, BusinessId, Name, IsActive) VALUES (10, {BusinessId}, 'Lobby', 1);
            INSERT INTO Machines (Id, BusinessId, Name, IsActive) VALUES (11, {BusinessId}, 'Old one', 0);
            INSERT INTO Machines (Id, BusinessId, Name, IsActive) VALUES (20, {OtherBusinessId}, 'Gym', 1);
            """;
        await seed.ExecuteNonQueryAsync();
    }
}
