using Inventory.Domain.FinancialConfiguration;
using Inventory.Infrastructure.Data;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Xunit;

namespace InventoryApi.Tests.Adapters.Persistence;

/// <summary>
/// The upgrade that adds the per-transaction commission type (issue #1420): every agreement that
/// exists before it becomes a <see cref="CommissionType.Percentage"/> agreement with its rate, basis,
/// dates, frequency, due days and timestamps unchanged and no amount per transaction, and the rate and
/// basis columns become nullable so a per-transaction agreement can be stored without them.
/// </summary>
public class AddPerTransactionSiteCommissionMigrationTests
{
    private const string PreviousMigration = "20261215114711_AddMachineFeedbackLinks";
    private const string TargetMigration = "20261217013013_AddPerTransactionSiteCommission";

    private const string Table = "SiteCommissionAgreements";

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

    /// <summary>
    /// Applies every remaining migration, so a read or a write through the model meets the schema the
    /// model describes. Nothing here is about a later migration: it exists because the model always
    /// describes the newest schema, and a later migration changed this table.
    /// </summary>
    private static async Task MigrateLatestAsync(DbContextOptions<AppDbContext> options)
    {
        await using var db = TestAppDbContext.Unrestricted(options);
        await db.Database.MigrateAsync();
    }

    [Fact]
    public async Task Every_existing_agreement_becomes_a_percentage_agreement_with_nothing_else_changed()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        var options = await PreviousSchemaAsync(connection);
        var before = await RawRowsAsync(connection);
        var columnsBefore = await MigrationSchemaProbe.ColumnNamesAsync(connection, Table);
        var indexesBefore = await MigrationSchemaProbe.IndexNamesAsync(connection, Table);

        await MigrateAsync(options, TargetMigration);

        Assert.Equal(before, await RawRowsAsync(connection));
        Assert.Equal(
            columnsBefore.Append("AmountPerTransaction").Append("CommissionType").Order(),
            (await MigrationSchemaProbe.ColumnNamesAsync(connection, Table)).Order());
        Assert.Equal(indexesBefore.Order(), (await MigrationSchemaProbe.IndexNamesAsync(connection, Table)).Order());

        // The raw rows and the schema above are what this migration did, and they were compared at
        // exactly its own target. The model-based reads below describe the newest schema - issue
        // #1421 added a column to this table - so the remaining migrations are applied first; the
        // values they read are the ones the comparison above already proved unchanged.
        await MigrateLatestAsync(options);

        await using var after = TestAppDbContext.Unrestricted(options);
        var agreements = await after.SiteCommissionAgreements.AsNoTracking().OrderBy(x => x.Id).ToListAsync();
        Assert.Equal(3, agreements.Count);
        Assert.All(agreements, agreement =>
        {
            Assert.Equal(CommissionType.Percentage, agreement.CommissionType);
            Assert.Null(agreement.AmountPerTransaction);
        });
        Assert.Equal(
            [(0.10m, CommissionBasis.GrossSales), (0.12m, CommissionBasis.CardSales), (0.05m, CommissionBasis.SalesExGst)],
            agreements.Select(agreement => (agreement.CommissionRate!.Value, agreement.Basis!.Value)));

        // The commission each one charges is unchanged: 10% of a $10 card sale is still $1.
        Assert.Equal(1m, SiteCommissionCalculator.CommissionAmount(agreements[0].ToDomain(), 10m, NayaxPaymentType.Card));
    }

    [Fact]
    public async Task A_per_transaction_agreement_can_be_stored_after_the_upgrade_without_a_rate_or_basis()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        var options = await PreviousSchemaAsync(connection);
        await MigrateAsync(options, TargetMigration);
        // The write below goes through the model, which describes the newest schema (see
        // MigrateLatestAsync): what this test pins is that the rate and basis became nullable.
        await MigrateLatestAsync(options);

        await using (var db = TestAppDbContext.For(options, BusinessId))
        {
            db.SiteCommissionAgreements.Add(new Inventory.Infrastructure.Models.SiteCommissionAgreement
            {
                SiteId = 92,
                EffectiveFrom = new DateTime(2027, 1, 1),
                CommissionType = CommissionType.PerTransaction,
                CommissionRate = null,
                Basis = null,
                AmountPerTransaction = 0.20m,
            });
            await db.SaveChangesAsync();
        }

        await using var read = TestAppDbContext.For(options, BusinessId);
        var stored = await read.SiteCommissionAgreements.AsNoTracking().SingleAsync(x => x.SiteId == 92);
        Assert.Equal(CommissionType.PerTransaction, stored.CommissionType);
        Assert.Equal(0.20m, stored.AmountPerTransaction);
        Assert.Null(stored.CommissionRate);
        Assert.Null(stored.Basis);
    }

    /// <summary>
    /// Every stored column of every agreement as SQLite holds it, read without the model, so the
    /// comparison covers values the model would not show and cannot be satisfied by a conversion.
    /// </summary>
    private static async Task<List<string>> RawRowsAsync(SqliteConnection connection)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = $"""
            SELECT "Id", "BusinessId", "SiteId", "EffectiveFrom", "EffectiveTo", "CommissionRate", "Frequency",
                   "Basis", "PaymentDueDaysAfterPeriodEnd", "CreatedAt", "UpdatedAt"
            FROM "{Table}" ORDER BY "Id"
            """;
        var rows = new List<string>();
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            var values = new object[reader.FieldCount];
            reader.GetValues(values);
            rows.Add(string.Join("|", values.Select(value => value is DBNull ? "NULL" : Convert.ToString(value, System.Globalization.CultureInfo.InvariantCulture))));
        }
        return rows;
    }

    /// <summary>
    /// Two businesses and three agreements over all three bases, one ended and one with due days.
    /// Written as SQL, because the model describes the schema after the migration and this seed has
    /// to fit the schema before it.
    /// </summary>
    private static async Task SeedPreviousSchemaAsync(SqliteConnection connection)
    {
        await using var seed = connection.CreateCommand();
        seed.CommandText = $"""
            INSERT INTO Businesses (Id, Name, Status, CreatedAtUtc, TimeZoneId)
                VALUES ({BusinessId}, 'Vending Co', 20, '2026-01-01 00:00:00', 'Australia/Sydney');
            INSERT INTO Businesses (Id, Name, Status, CreatedAtUtc, TimeZoneId)
                VALUES ({OtherBusinessId}, 'Second Vending Co', 20, '2026-02-01 00:00:00', 'Australia/Brisbane');

            INSERT INTO {Table} (Id, BusinessId, SiteId, EffectiveFrom, EffectiveTo, CommissionRate, Frequency, Basis,
                                 PaymentDueDaysAfterPeriodEnd, CreatedAt, UpdatedAt)
                VALUES (1, {BusinessId}, 91, '2026-01-01 00:00:00', '2026-06-30 00:00:00', '0.1', 1, 0, 14,
                        '2026-01-01 01:00:00', '2026-06-30 02:00:00');
            INSERT INTO {Table} (Id, BusinessId, SiteId, EffectiveFrom, EffectiveTo, CommissionRate, Frequency, Basis,
                                 PaymentDueDaysAfterPeriodEnd, CreatedAt, UpdatedAt)
                VALUES (2, {BusinessId}, 91, '2026-07-01 00:00:00', NULL, '0.12', 2, 1, NULL,
                        '2026-07-01 01:00:00', '2026-07-01 01:00:00');
            INSERT INTO {Table} (Id, BusinessId, SiteId, EffectiveFrom, EffectiveTo, CommissionRate, Frequency, Basis,
                                 PaymentDueDaysAfterPeriodEnd, CreatedAt, UpdatedAt)
                VALUES (3, {OtherBusinessId}, 91, '2026-02-01 00:00:00', NULL, '0.05', 0, 2, NULL,
                        '2026-02-01 01:00:00', '2026-02-01 01:00:00');
            """;
        await seed.ExecuteNonQueryAsync();
    }
}
