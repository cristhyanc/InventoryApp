using Inventory.Application.Commissions;
using Inventory.Application.Reporting.Bookkeeping;
using Inventory.Application.Reporting.Daily;
using Inventory.Application.Reporting.Reconciliation;
using Inventory.Application.Reporting.Shared;
using Inventory.Domain.FinancialConfiguration;
using Inventory.Infrastructure.Data;
using Inventory.Infrastructure.Models;
using Inventory.Infrastructure.Reporting.Persistence;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Moq;
using Xunit;

namespace InventoryApi.Tests.Adapters.Persistence;

/// <summary>
/// Issue #1262 (audit REP-03, REP-04, REP-05): one reimbursed day or period gets the same expected
/// net reimbursement and the same status in the Daily, Bookkeeping and Reconciliation reports,
/// because all three call the one shared <c>ReimbursementComparisonPolicy</c>. Each fixture runs
/// through the real EF adapters over relational SQLite and the real use cases, so the facts every
/// report reads - the imported <c>Total</c>, its fee rows and the card sales on each date - are the
/// ones the policy is fed in production.
/// </summary>
public class OneReimbursementRuleAcrossReportsTests
{
    private static readonly DateTime FixtureDay = new(2026, 9, 10);

    private static async Task<SqliteConnection> CreateSqliteAsync()
    {
        var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var setup = TestAppDbContext.Unrestricted(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options);
        await setup.Database.EnsureCreatedAsync();
        return connection;
    }

    private static AppDbContext Db(SqliteConnection connection) =>
        TestAppDbContext.Unrestricted(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options);

    private static NayaxSales CardSale(long id, DateTime when, decimal amount, long machineId = 10) => new()
    {
        TransactionID = id,
        MachineID = machineId,
        SettlementValue = amount,
        PaymentMethod = "Credit Card",
        TransactionStatusId = NayaxTransactionStatusIds.Completed,
        MachineAuthorizationTime = when.AddHours(12),
        CostOfGoodsSold = amount / 2m
    };

    /// <summary>
    /// One imported payout settling <paramref name="from"/> to <paramref name="to"/>: Nayax reports
    /// <paramref name="reportedGross"/> of card sales, deducts a processing fee of
    /// <paramref name="feeExGst"/> plus 10% GST, and pays <paramref name="total"/>.
    /// </summary>
    private static ImportedFile Payout(DateTime from, DateTime to, decimal reportedGross, decimal feeExGst, decimal total)
    {
        var file = new ImportedFile { FileName = $"{from:yyyyMMdd}.xml", FileHash = $"{from:yyyyMMdd}-{to:yyyyMMdd}", ImportedAt = DateTime.UtcNow };
        var reimbursement = new ImportedReimbursement
        {
            ReimbursementStartDate = from,
            ReimbursementEndDate = to,
            ReimbursementPayoutDate = to.AddDays(3),
            IsReimbursement = true,
            Total = total
        };
        reimbursement.PaymentMethods.Add(new ImportedPaymentMethod
        {
            PaymentMethodDescription = "Credit Card",
            TotalSalesCount = 1,
            TotalSalesSum = reportedGross
        });
        reimbursement.Fees.Add(new ImportedFee
        {
            FeesTypeId = "processing",
            FeeTypeDescription = "Processing fee",
            TotalSum = feeExGst,
            TotalSumWithVat = feeExGst * 1.1m,
            VatPercentage = 10m
        });
        file.Reimbursements.Add(reimbursement);
        return file;
    }

    private static Task<DailyReportDto> Daily(AppDbContext db, DateTime from, DateTime to, long? machineId = null) =>
        new GetDailyReport(new EfDailyReportFactsProvider(db, TestFinancialUseCases.ProcessingFees(db), TestFinancialUseCases.TrivialCalendar))
            .Handle(new ReportingFilterDto(from, to, machineId), CancellationToken.None);

    private static Task<BookkeepingReportDto> Bookkeeping(AppDbContext db, DateTime from, DateTime to) =>
        new GetBookkeepingReport(new EfBookkeepingReportFactsProvider(
                db, TestFinancialUseCases.ProcessingFees(db), EmptyCommissions(), TestFinancialUseCases.TrivialCalendar))
            .Handle(new ReportingFilterDto(from, to), CancellationToken.None);

    private static Task<ReconciliationReportDto> Reconciliation(AppDbContext db, DateTime from, DateTime to) =>
        new GetReconciliationReport(new EfReconciliationReportFactsProvider(db, TestFinancialUseCases.TrivialCalendar))
            .Handle(new ReportingFilterDto(from, to), 0.01m, CancellationToken.None);

    private static IGetSiteCommissionReport EmptyCommissions()
    {
        var mock = new Mock<IGetSiteCommissionReport>();
        mock.Setup(x => x.HandleBusinessPeriod(It.IsAny<SiteCommissionBusinessPeriod>(), It.IsAny<long?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((SiteCommissionBusinessPeriod period, long? _, CancellationToken _) =>
                new SiteCommissionReport(period.FirstBusinessDate, period.LastBusinessDate, []));
        return mock.Object;
    }

    /// <summary>
    /// The issue's fixture: 10 Sep 2026, one $100 card sale, a single-day payout reporting $100
    /// gross with a $2.50 fee plus $0.25 GST that paid $97.25. The Daily report used to compare
    /// $100 with $97.25 and call it a mismatch; every report now expects $97.25 and reconciles.
    /// </summary>
    [Fact]
    public async Task A_single_day_payout_net_of_fees_is_reconciled_in_daily_bookkeeping_and_reconciliation()
    {
        await using var connection = await CreateSqliteAsync();
        await using var db = Db(connection);
        db.NayaxSales.Add(CardSale(1, FixtureDay, 100m));
        db.ImportedFiles.Add(Payout(FixtureDay, FixtureDay, reportedGross: 100m, feeExGst: 2.50m, total: 97.25m));
        await db.SaveChangesAsync();

        var daily = await Daily(db, FixtureDay, FixtureDay);
        var bookkeeping = await Bookkeeping(db, FixtureDay, FixtureDay);
        var reconciliation = await Reconciliation(db, FixtureDay, FixtureDay);

        var day = Assert.Single(daily.Rows);
        Assert.Equal("Reconciled", day.ReconciliationStatus);
        Assert.Equal(97.25m, day.ExpectedReimbursement);
        Assert.Equal(0m, day.ReimbursementDifference);

        Assert.Equal("Reconciled", bookkeeping.ReconciliationStatus);
        Assert.Equal(97.25m, bookkeeping.ExpectedReimbursement);
        Assert.Equal(0m, bookkeeping.ReimbursementDifference);

        var period = Assert.Single(reconciliation.PeriodRows);
        Assert.Equal("Reconciled", period.Status);
        Assert.Equal(97.25m, period.ExpectedNetReimbursement);
        Assert.Equal(0m, period.SettlementDifference);
        Assert.Equal("Reconciled", reconciliation.Status);

        Assert.Equal(day.ReconciliationStatus, bookkeeping.ReconciliationStatus);
        Assert.Equal(day.ReconciliationStatus, period.SettlementStatus);
    }

    /// <summary>
    /// The application recorded $100 of card sales but Nayax reported $95 gross for the day and paid
    /// $95 less its fees. Reconciliation keeps the $5 gross difference visible, and no report calls
    /// the day reconciled: the shared rule expects from the recorded sales, not from Nayax's gross.
    /// </summary>
    [Fact]
    public async Task A_gross_difference_against_nayax_stays_visible_and_no_report_reconciles_it()
    {
        await using var connection = await CreateSqliteAsync();
        await using var db = Db(connection);
        db.NayaxSales.Add(CardSale(1, FixtureDay, 100m));
        db.ImportedFiles.Add(Payout(FixtureDay, FixtureDay, reportedGross: 95m, feeExGst: 2.50m, total: 92.25m));
        await db.SaveChangesAsync();

        var daily = await Daily(db, FixtureDay, FixtureDay);
        var bookkeeping = await Bookkeeping(db, FixtureDay, FixtureDay);
        var reconciliation = await Reconciliation(db, FixtureDay, FixtureDay);

        Assert.Equal(5m, reconciliation.GrossDifference);
        Assert.Equal("Mismatch", reconciliation.GrossStatus);
        Assert.NotEqual("Reconciled", reconciliation.Status);
        Assert.Equal("Mismatch", Assert.Single(daily.Rows).ReconciliationStatus);
        Assert.Equal("Mismatch", bookkeeping.ReconciliationStatus);
        Assert.Equal(-5m, bookkeeping.ReimbursementDifference);
        Assert.Equal(-5m, reconciliation.SettlementDifference);
    }

    /// <summary>
    /// Audit REP-04: a $50 card sale on 12 Sep settled only by a payout covering 12-13 Sep. The day
    /// has no payout of its own, so Daily reports "Period only" with no per-day difference instead
    /// of comparing $50 with nothing and calling it a mismatch.
    /// </summary>
    [Fact]
    public async Task A_day_covered_only_by_a_multi_day_payout_is_period_only_in_daily()
    {
        await using var connection = await CreateSqliteAsync();
        await using var db = Db(connection);
        var day = new DateTime(2026, 9, 12);
        db.NayaxSales.Add(CardSale(1, day, 50m));
        db.ImportedFiles.Add(Payout(day, day.AddDays(1), reportedGross: 50m, feeExGst: 1.25m, total: 48.625m));
        await db.SaveChangesAsync();

        var daily = await Daily(db, day, day);
        var bookkeeping = await Bookkeeping(db, day, day);

        var row = Assert.Single(daily.Rows);
        Assert.Equal("Period only", row.ReconciliationStatus);
        Assert.Null(row.ReimbursementDifference);
        Assert.False(row.IsReconciled);
        Assert.Equal("Period only", bookkeeping.ReconciliationStatus);
        Assert.Contains(GetDailyReport.PeriodOnlyNote, daily.DataQuality.Notes ?? []);
    }

    /// <summary>
    /// Audit REP-05: 1-30 Sep with a matched $100 day (10 Sep) and an unpaid $60 day (20 Sep). The
    /// headline compares only the matched period, so its difference is zero, the $60 is reported as
    /// not yet reimbursed, and the range is not a mismatch.
    /// </summary>
    [Fact]
    public async Task Unpaid_days_are_not_yet_reimbursed_rather_than_a_reconciliation_difference()
    {
        await using var connection = await CreateSqliteAsync();
        await using var db = Db(connection);
        db.NayaxSales.AddRange(CardSale(1, FixtureDay, 100m), CardSale(2, new DateTime(2026, 9, 20), 60m));
        db.ImportedFiles.Add(Payout(FixtureDay, FixtureDay, reportedGross: 100m, feeExGst: 2.50m, total: 97.25m));
        await db.SaveChangesAsync();

        var report = await Reconciliation(db, new DateTime(2026, 9, 1), new DateTime(2026, 9, 30));

        Assert.Equal(160m, report.CardSales);
        Assert.Equal(100m, report.CardTransactionSales);
        Assert.Equal(0m, report.GrossDifference);
        Assert.Equal(0m, report.SettlementDifference);
        Assert.Equal(60m, report.NotYetReimbursedCardSales);
        Assert.Equal(0m, report.PartlyCoveredPayoutCardSales);
        Assert.NotEqual("Mismatch", report.Status);
        Assert.Equal("Reconciled", report.Status);
        Assert.Equal(60m, report.Totals!.NotYetReimbursedCardSales);
    }

    /// <summary>A range every one of whose card sales a matched payout settles still reconciles.</summary>
    [Fact]
    public async Task A_fully_matched_range_still_reconciles_with_nothing_outstanding()
    {
        await using var connection = await CreateSqliteAsync();
        await using var db = Db(connection);
        db.NayaxSales.AddRange(CardSale(1, FixtureDay, 100m), CardSale(2, new DateTime(2026, 9, 20), 60m));
        db.ImportedFiles.AddRange(
            Payout(FixtureDay, FixtureDay, reportedGross: 100m, feeExGst: 2.50m, total: 97.25m),
            Payout(new DateTime(2026, 9, 20), new DateTime(2026, 9, 20), reportedGross: 60m, feeExGst: 1.50m, total: 58.35m));
        await db.SaveChangesAsync();

        var report = await Reconciliation(db, new DateTime(2026, 9, 1), new DateTime(2026, 9, 30));

        Assert.Equal(160m, report.CardTransactionSales);
        Assert.Equal(0m, report.GrossDifference);
        Assert.Equal(0m, report.SettlementDifference);
        Assert.Equal(0m, report.NotYetReimbursedCardSales);
        Assert.Equal("Reconciled", report.Status);
    }

    /// <summary>
    /// Card sales inside a payout that extends past the requested range are neither compared nor
    /// called unpaid: they are reported as belonging to a payout the range cuts.
    /// </summary>
    [Fact]
    public async Task Sales_in_a_payout_the_range_cuts_are_reported_apart_from_unpaid_sales()
    {
        await using var connection = await CreateSqliteAsync();
        await using var db = Db(connection);
        db.NayaxSales.AddRange(CardSale(1, FixtureDay, 100m), CardSale(2, new DateTime(2026, 9, 30), 40m));
        db.ImportedFiles.AddRange(
            Payout(FixtureDay, FixtureDay, reportedGross: 100m, feeExGst: 2.50m, total: 97.25m),
            Payout(new DateTime(2026, 9, 28), new DateTime(2026, 10, 4), reportedGross: 300m, feeExGst: 7.50m, total: 291.75m));
        await db.SaveChangesAsync();

        var report = await Reconciliation(db, new DateTime(2026, 9, 1), new DateTime(2026, 9, 30));

        Assert.Equal(100m, report.CardTransactionSales);
        Assert.Equal(40m, report.PartlyCoveredPayoutCardSales);
        Assert.Equal(0m, report.NotYetReimbursedCardSales);
        Assert.Equal("Reconciled", report.Status);
    }

    /// <summary>
    /// Review of PR #1405: Nayax pays one account-level net <c>Total</c>, and the import carries
    /// each machine's gross (<c>TotalBillableTransactionAmount</c>) but no per-machine net. Two
    /// machines each sell $100 on a single-day payout reporting $200 gross, $5 fees plus $0.50 GST
    /// and paying $194.50. The account reconciles; filtered to either machine, the day must not
    /// publish $194.50 as that machine's payout or call it a mismatch because the other machine
    /// sold too - it is "Not comparable", with no net reimbursement and no difference.
    /// </summary>
    [Fact]
    public async Task A_machine_filtered_day_is_not_compared_with_the_account_level_net_payout()
    {
        await using var connection = await CreateSqliteAsync();
        await using var db = Db(connection);
        db.NayaxSales.Add(CardSale(1, FixtureDay, 100m, machineId: 10));
        db.NayaxSales.Add(CardSale(2, FixtureDay, 100m, machineId: 20));
        var file = Payout(FixtureDay, FixtureDay, reportedGross: 200m, feeExGst: 5m, total: 194.50m);
        var reimbursement = file.Reimbursements.Single();
        reimbursement.Devices.Add(new ImportedReimbursementDevice { MachineNumber = "10", TotalBillableTransactionAmount = 100m });
        reimbursement.Devices.Add(new ImportedReimbursementDevice { MachineNumber = "20", TotalBillableTransactionAmount = 100m });
        db.ImportedFiles.Add(file);
        await db.SaveChangesAsync();

        var account = await Daily(db, FixtureDay, FixtureDay);
        var accountDay = Assert.Single(account.Rows);
        Assert.Equal("Reconciled", accountDay.ReconciliationStatus);
        Assert.Equal(194.50m, accountDay.NetReimbursement);
        Assert.Equal(0m, accountDay.ReimbursementDifference);

        foreach (var machineId in new long[] { 10, 20 })
        {
            var filtered = await Daily(db, FixtureDay, FixtureDay, machineId);
            var day = Assert.Single(filtered.Rows);
            Assert.Equal(100m, day.CardSales);
            Assert.Equal(100m, day.ImportedReimbursement);
            Assert.Equal("Not comparable", day.ReconciliationStatus);
            Assert.False(day.IsReconciled);
            Assert.Null(day.NetReimbursement);
            Assert.Null(day.ReimbursementDifference);
            Assert.NotNull(filtered.Totals);
            Assert.Null(filtered.Totals.NetReimbursement);
            Assert.Contains(GetDailyReport.MachineNetNotAllocatedNote, filtered.DataQuality.Notes ?? []);
        }
    }
}
