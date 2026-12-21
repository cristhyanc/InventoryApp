using Inventory.Infrastructure.Data;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Xunit;

namespace InventoryApi.Tests.Adapters.Persistence;

/// <summary>
/// The upgrade that adds the operator's feedback inbox (issue #1413): two additive columns on the
/// existing customer feedback, one new notes table with its indexes, every submission the anonymous
/// routes already stored preserved and backfilled at revision 1, a fresh database migrating straight
/// through, and a rollback that removes only what this migration added.
///
/// <para>It also stands in for the designer file this migration does not have: the migration carries
/// its <c>[DbContext]</c>/<c>[Migration]</c> attributes inline and builds no target model (see the
/// migration's own remarks), so these tests are what prove the generated <c>Up</c> and <c>Down</c>
/// SQL is right against a real SQLite database rather than a model snapshot.</para>
/// </summary>
public class AddFeedbackInboxMigrationTests
{
    private const string PreviousMigration = "20261217013352_AddCustomerFeedback";
    private const string TargetMigration = "20261221041500_AddFeedbackInbox";

    private const string FeedbackTable = "CustomerFeedback";
    private const string NotesTable = "CustomerFeedbackNotes";

    /// <summary>
    /// The previous schema with one business, one machine, one feedback link and two submissions
    /// already stored - the state a real database is in before this release.
    /// </summary>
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
            INSERT INTO CustomerFeedback
                (Id, BusinessId, MachineId, LinkId, ClientRequestId, Category, Message, ReceivedAtUtc, Status)
                VALUES (100, 1, 10, 5, 'f0a0d0c0-0000-0000-0000-000000000001', 3, 'It ate my money',
                        '2026-12-18 02:00:00', 1);
            INSERT INTO CustomerFeedback
                (Id, BusinessId, MachineId, LinkId, ClientRequestId, Category, Message, ReceivedAtUtc, Status,
                 ReplyEmail)
                VALUES (101, 1, 10, 5, 'f0a0d0c0-0000-0000-0000-000000000002', 5, 'Nice machine',
                        '2026-12-19 02:00:00', 1, 'customer@example.com');
            """;
        await seed.ExecuteNonQueryAsync();
        return options;
    }

    private static async Task MigrateAsync(DbContextOptions<AppDbContext> options, string? target = null)
    {
        await using var db = TestAppDbContext.Unrestricted(options);
        await db.GetService<IMigrator>().MigrateAsync(target);
    }

    /// <summary>
    /// The upgrade adds the notes table and its indexes and leaves every stored submission in place,
    /// with its message and the customer's reply address untouched.
    /// </summary>
    [Fact]
    public async Task The_upgrade_adds_an_empty_notes_table_and_preserves_every_submission()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        var options = await PreviousSchemaAsync(connection);
        var tablesBefore = await MigrationSchemaProbe.TableNamesAsync(connection);
        Assert.DoesNotContain(NotesTable, tablesBefore);

        await MigrateAsync(options, TargetMigration);

        Assert.Equal(
            tablesBefore.Append(NotesTable).Order(),
            (await MigrationSchemaProbe.TableNamesAsync(connection)).Order());
        Assert.Equal(
            [
                "IX_CustomerFeedbackNotes_BusinessId",
                "IX_CustomerFeedbackNotes_BusinessId_FeedbackId_CreatedAtUtc",
                "IX_CustomerFeedbackNotes_FeedbackId",
            ],
            (await MigrationSchemaProbe.IndexNamesAsync(connection, NotesTable)).Order());
        Assert.Equal(0L, await MigrationSchemaProbe.RowCountAsync(connection, NotesTable));
        Assert.Equal(2L, await MigrationSchemaProbe.RowCountAsync(connection, FeedbackTable));

        await using var db = TestAppDbContext.For(options, 1);
        var preserved = await db.CustomerFeedback.AsNoTracking().OrderBy(row => row.Id).ToListAsync();
        Assert.Equal(["It ate my money", "Nice machine"], preserved.Select(row => row.Message));
        Assert.Equal([null, "customer@example.com"], preserved.Select(row => row.ReplyEmail));
    }

    /// <summary>
    /// Every submission already stored is backfilled at revision 1 - so the first inbox write of an
    /// existing item presents 1 like every other - with no status instant, because no operator has
    /// moved any of them on.
    /// </summary>
    [Fact]
    public async Task Every_stored_submission_is_backfilled_at_revision_one_with_no_status_instant()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        var options = await PreviousSchemaAsync(connection);

        await MigrateAsync(options, TargetMigration);

        await using var db = TestAppDbContext.For(options, 1);
        var preserved = await db.CustomerFeedback.AsNoTracking().OrderBy(row => row.Id).ToListAsync();
        Assert.Equal([1, 1], preserved.Select(row => row.Revision));
        Assert.All(preserved, row => Assert.Null(row.StatusChangedAtUtc));
        Assert.All(preserved, row => Assert.Null(row.ResolvedAtUtc));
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
        Assert.Empty(await db.CustomerFeedbackNotes.ToListAsync());
    }

    /// <summary>
    /// Rolling the migration back drops the notes and the two columns and leaves every customer
    /// submission exactly as it was, which is what makes rolling the schema back a recoverable
    /// decision rather than a data loss.
    /// </summary>
    [Fact]
    public async Task Rolling_the_migration_back_removes_only_what_it_added()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        var options = await PreviousSchemaAsync(connection);
        var tablesBefore = await MigrationSchemaProbe.TableNamesAsync(connection);
        var feedbackColumnsBefore = await MigrationSchemaProbe.ColumnNamesAsync(connection, FeedbackTable);
        var feedbackIndexesBefore = await MigrationSchemaProbe.IndexNamesAsync(connection, FeedbackTable);

        await MigrateAsync(options, TargetMigration);
        await MigrateAsync(options, PreviousMigration);

        Assert.Equal(tablesBefore.Order(), (await MigrationSchemaProbe.TableNamesAsync(connection)).Order());
        Assert.Equal(
            feedbackColumnsBefore.Order(),
            (await MigrationSchemaProbe.ColumnNamesAsync(connection, FeedbackTable)).Order());
        Assert.Equal(
            feedbackIndexesBefore.Order(),
            (await MigrationSchemaProbe.IndexNamesAsync(connection, FeedbackTable)).Order());
        Assert.Equal(2L, await MigrationSchemaProbe.RowCountAsync(connection, FeedbackTable));
    }
}
