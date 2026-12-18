using Inventory.Domain.FinancialConfiguration;
using Inventory.Infrastructure.Data;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Xunit;

namespace InventoryApi.Tests.Adapters.Persistence;

/// <summary>
/// The upgrade that adds the party an agreement is paid to (issue #1421): every agreement that
/// exists before it keeps every value it had and becomes the site's own agreement - shown as "Site",
/// charging exactly what it charged - and the site's unique key gains the party, so two parties may
/// start on one date while two agreements for one party on one date are still refused.
/// </summary>
public class AddSiteCommissionAgreementPaidToMigrationTests
{
    private const string PreviousMigration = "20261217013352_AddCustomerFeedback";
    private const string TargetMigration = "20261218090000_AddSiteCommissionAgreementPaidTo";

    private const string Table = "SiteCommissionAgreements";

    private const int BusinessId = 1;
    private const int OtherBusinessId = 2;
    private const long SiteId = 91;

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
    public async Task Every_existing_agreement_becomes_the_sites_own_with_nothing_else_changed()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        var options = await PreviousSchemaAsync(connection);
        var before = await RawRowsAsync(connection);
        var columnsBefore = await MigrationSchemaProbe.ColumnNamesAsync(connection, Table);

        await MigrateAsync(options, TargetMigration);

        Assert.Equal(before, await RawRowsAsync(connection));
        Assert.Equal(
            columnsBefore.Append("PaidTo").Order(),
            (await MigrationSchemaProbe.ColumnNamesAsync(connection, Table)).Order());

        await using var after = TestAppDbContext.Unrestricted(options);
        var agreements = await after.SiteCommissionAgreements.AsNoTracking().OrderBy(x => x.Id).ToListAsync();
        Assert.Equal(3, agreements.Count);
        Assert.All(agreements, agreement =>
        {
            Assert.Equal(string.Empty, agreement.PaidTo);
            Assert.True(SiteCommissionParty.IsSite(agreement.ToDomain().PaidTo));
            Assert.Equal("Site", SiteCommissionParty.DisplayName(agreement.ToDomain().PaidTo));
        });

        // The commission each one charges is unchanged: 10% of a $10 card sale is still $1, and the
        // site's own agreement is the one that covers the date.
        var coverage = EffectiveFinancialConfiguration.ResolveCoverage(
            agreements.Where(x => x.BusinessId == BusinessId).Select(x => x.ToDomain()),
            SiteId,
            new DateTime(2026, 3, 1));
        Assert.Equal(1m, SiteCommissionCalculator.CommissionAmount(
            coverage.Agreements, 10m, NayaxPaymentType.Card));
    }

    /// <summary>
    /// The unique key becomes (business, site, party, start date): two parties may start on one date,
    /// and a second agreement for the same party on that date is still refused by the database.
    /// </summary>
    [Fact]
    public async Task The_unique_key_gains_the_party()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        var options = await PreviousSchemaAsync(connection);
        await MigrateAsync(options, TargetMigration);

        var indexes = await MigrationSchemaProbe.IndexNamesAsync(connection, Table);
        Assert.Contains("IX_SiteCommissionAgreements_BusinessId_SiteId_PaidTo_EffectiveFrom", indexes);
        Assert.DoesNotContain("IX_SiteCommissionAgreements_BusinessId_SiteId_EffectiveFrom", indexes);

        var start = new DateTime(2027, 1, 1);
        await using (var db = TestAppDbContext.For(options, BusinessId))
        {
            db.SiteCommissionAgreements.Add(Agreement(start, "JNV Vending", 0.20m));
            db.SiteCommissionAgreements.Add(Agreement(start, string.Empty, 0.30m));
            await db.SaveChangesAsync();
        }

        await using (var duplicate = TestAppDbContext.For(options, BusinessId))
        {
            duplicate.SiteCommissionAgreements.Add(Agreement(start, "JNV Vending", 0.25m));
            await Assert.ThrowsAsync<DbUpdateException>(() => duplicate.SaveChangesAsync());
        }

        await using var read = TestAppDbContext.For(options, BusinessId);
        var stored = await read.SiteCommissionAgreements.AsNoTracking()
            .Where(x => x.EffectiveFrom == start).OrderBy(x => x.PaidTo).ToListAsync();
        Assert.Equal([string.Empty, "JNV Vending"], stored.Select(x => x.PaidTo));
        Assert.Equal([0.30m, 0.20m], stored.Select(x => x.AmountPerTransaction));
    }

    private static Inventory.Infrastructure.Models.SiteCommissionAgreement Agreement(
        DateTime start, string paidTo, decimal amountPerTransaction) => new()
        {
            SiteId = 92,
            EffectiveFrom = start,
            PaidTo = paidTo,
            CommissionType = CommissionType.PerTransaction,
            AmountPerTransaction = amountPerTransaction,
        };

    /// <summary>
    /// Every stored column of every agreement as SQLite holds it, read without the model, so the
    /// comparison covers values the model would not show and cannot be satisfied by a conversion.
    /// </summary>
    private static async Task<List<string>> RawRowsAsync(SqliteConnection connection)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = $"""
            SELECT "Id", "BusinessId", "SiteId", "EffectiveFrom", "EffectiveTo", "CommissionRate", "Frequency",
                   "Basis", "PaymentDueDaysAfterPeriodEnd", "CreatedAt", "UpdatedAt", "CommissionType",
                   "AmountPerTransaction"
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
                                 PaymentDueDaysAfterPeriodEnd, CreatedAt, UpdatedAt, CommissionType, AmountPerTransaction)
                VALUES (1, {BusinessId}, {SiteId}, '2026-01-01 00:00:00', NULL, '0.1', 1, 0, 14,
                        '2026-01-01 01:00:00', '2026-06-30 02:00:00', 0, NULL);
            INSERT INTO {Table} (Id, BusinessId, SiteId, EffectiveFrom, EffectiveTo, CommissionRate, Frequency, Basis,
                                 PaymentDueDaysAfterPeriodEnd, CreatedAt, UpdatedAt, CommissionType, AmountPerTransaction)
                VALUES (2, {BusinessId}, 92, '2026-07-01 00:00:00', NULL, NULL, 2, NULL, NULL,
                        '2026-07-01 01:00:00', '2026-07-01 01:00:00', 1, '0.2');
            INSERT INTO {Table} (Id, BusinessId, SiteId, EffectiveFrom, EffectiveTo, CommissionRate, Frequency, Basis,
                                 PaymentDueDaysAfterPeriodEnd, CreatedAt, UpdatedAt, CommissionType, AmountPerTransaction)
                VALUES (3, {OtherBusinessId}, {SiteId}, '2026-02-01 00:00:00', NULL, '0.05', 0, 2, NULL,
                        '2026-02-01 01:00:00', '2026-02-01 01:00:00', 0, NULL);
            """;
        await seed.ExecuteNonQueryAsync();
    }
}
