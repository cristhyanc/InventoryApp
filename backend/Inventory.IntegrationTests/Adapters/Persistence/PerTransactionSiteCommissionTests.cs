using Inventory.Application.Commissions;
using Inventory.Application.Nayax;
using Inventory.Application.Reporting.Bookkeeping;
using Inventory.Application.Reporting.Dashboard;
using Inventory.Application.Reporting.Daily;
using Inventory.Application.Reporting.Export;
using Inventory.Application.Reporting.Gst;
using Inventory.Application.Reporting.MachineProfitability;
using Inventory.Application.Reporting.ProductProfitability;
using Inventory.Application.Reporting.Reconciliation;
using Inventory.Application.Reporting.Shared;
using Inventory.Application.Reporting.Transactions;
using Inventory.Application.Time;
using Inventory.Domain.FinancialConfiguration;
using Inventory.Domain.Providers;
using Inventory.Domain.Sites;
using Inventory.Infrastructure.Data;
using Inventory.Infrastructure.Models;
using Inventory.Infrastructure.Persistence;
using Inventory.Infrastructure.Reporting.Persistence;
using Inventory.Infrastructure.Sites;
using InventoryApi.Tests.Application.Time;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Moq;
using Xunit;

namespace InventoryApi.Tests.Adapters.Persistence;

/// <summary>
/// Issue #1420: a site commission agreement charged as a fixed amount per completed transaction.
/// Every place that calculates commission goes through <see cref="SiteCommissionCalculator"/> for
/// both types - the Commission report, the Transactions report and its export, bookkeeping and the
/// reports dashboard that compose the Commission report, Machine Profitability and its export, and
/// the site products estimate - so each is asked here for the per-transaction answer over the same
/// relational SQLite data, with the real <c>Australia/Sydney</c> business calendar.
/// </summary>
public class PerTransactionSiteCommissionTests
{
    private static readonly IBusinessCalendar Sydney = new FixedSydneyTime(new DateTime(2026, 10, 5, 3, 0, 0)).Calendar;

    private static readonly DateTime Sunday = new(2026, 10, 4);
    private static readonly DateTime Monday = new(2026, 10, 5);

    private const long MachineId = 10;
    private const long OtherMachineId = 11;
    private const long SiteId = 91;

    /// <summary>00:30 Monday 5 October 2026 in Sydney (AEDT, +11) - 13:30Z on Sunday.</summary>
    private static readonly DateTime MondayMorningUtc = new(2026, 10, 4, 13, 30, 0, DateTimeKind.Utc);

    /// <summary>23:59 Sunday 4 October 2026 in Sydney - the same UTC date as <see cref="MondayMorningUtc"/>.</summary>
    private static readonly DateTime SundayNightUtc = new(2026, 10, 4, 12, 59, 0, DateTimeKind.Utc);

    [Fact]
    public async Task One_hundred_completed_sales_at_thirty_cents_owe_thirty_dollars_and_cancelled_sales_never_count()
    {
        await using var connection = await CreateSqliteAsync();
        await using (var seed = Context(connection))
        {
            seed.SiteCommissionAgreements.Add(PerTransactionAgreement(0.30m, new DateTime(2026, 1, 1), null));
            seed.NayaxSales.AddRange(Sales(1, 100, MondayMorningUtc, 2.50m));
            seed.NayaxSales.AddRange(Sales(1001, 10, MondayMorningUtc, 2.50m, status: NayaxTransactionStatusIds.CancelledOrDeclined26));
            seed.NayaxSales.AddRange(Sales(2001, 3, MondayMorningUtc, 2.50m, status: NayaxTransactionStatusIds.Refunded));
            seed.NayaxSales.AddRange(Sales(3001, 2, MondayMorningUtc, 2.50m, status: NayaxTransactionStatusIds.PendingBatch));
            await seed.SaveChangesAsync();
        }

        await using var db = Context(connection);
        var row = Assert.Single((await SiteCommissions(db).Handle(Monday, Monday, null, CancellationToken.None)).Rows);

        Assert.Equal(30.00m, row.CommissionDue);
        Assert.Equal(100, row.ChargedTransactionCount);
        Assert.Equal(CommissionType.PerTransaction, row.CommissionType);
        Assert.Equal(0.30m, row.AmountPerTransaction);
        Assert.Null(row.CommissionRate);
        Assert.Null(row.Basis);
        Assert.Equal(250m, row.GrossSales);
        Assert.Equal(250m, row.EligibleSales);
        Assert.False(row.UsesMultipleRates);
        Assert.Null(row.DataQuality);
        var machine = Assert.Single(row.Machines);
        Assert.Equal(100, machine.ChargedTransactionCount);
        Assert.Equal(30.00m, machine.CommissionDue);
        Assert.Null(machine.SinglePercentageRate);
    }

    [Fact]
    public async Task Card_and_cash_sales_are_charged_alike_and_a_zero_value_sale_is_not()
    {
        await using var connection = await CreateSqliteAsync();
        await using (var seed = Context(connection))
        {
            seed.SiteCommissionAgreements.Add(PerTransactionAgreement(0.30m, new DateTime(2026, 1, 1), null));
            seed.NayaxSales.AddRange(Sales(1, 80, MondayMorningUtc, 3m));
            seed.NayaxSales.AddRange(Sales(101, 20, MondayMorningUtc, 3m, paymentMethod: "Cash"));
            seed.NayaxSales.AddRange(Sales(201, 5, MondayMorningUtc, 0m));
            await seed.SaveChangesAsync();
        }

        await using var db = Context(connection);
        var row = Assert.Single((await SiteCommissions(db).Handle(Monday, Monday, null, CancellationToken.None)).Rows);

        Assert.Equal(30.00m, row.CommissionDue);
        Assert.Equal(100, row.ChargedTransactionCount);
        Assert.Equal(240m, row.CardSales);
        Assert.Equal(60m, row.CashSales);
        Assert.Equal(105, Assert.Single(row.Machines).TransactionCount);
    }

    [Fact]
    public async Task Fifty_sales_at_twenty_cents_then_fifty_at_thirty_cents_owe_twenty_five_dollars_and_note_the_change()
    {
        await using var connection = await CreateSqliteAsync();
        await using (var seed = Context(connection))
        {
            seed.SiteCommissionAgreements.AddRange(
                PerTransactionAgreement(0.20m, new DateTime(2026, 1, 1), Sunday),
                PerTransactionAgreement(0.30m, Monday, null));
            seed.NayaxSales.AddRange(Sales(1, 50, SundayNightUtc, 2m));
            seed.NayaxSales.AddRange(Sales(101, 50, MondayMorningUtc, 2m));
            await seed.SaveChangesAsync();
        }

        await using var db = Context(connection);
        var row = Assert.Single((await SiteCommissions(db).Handle(Sunday, Monday, null, CancellationToken.None)).Rows);

        Assert.Equal(25.00m, row.CommissionDue);
        Assert.Equal(100, row.ChargedTransactionCount);
        Assert.True(row.UsesMultipleRates);
        Assert.Contains(
            "Multiple commission rates or amounts per transaction were used in this period; the displayed rate or amount is representative.",
            row.DataQuality);
        Assert.False(row.HasConfigurationGap);
        Assert.False(row.HasOverlap);
        Assert.Null(Assert.Single(row.Machines).SinglePercentageRate);
    }

    /// <summary>
    /// A site that ends a 10% agreement on Sunday and starts $0.20 per transaction on Monday: the
    /// 23:59 Sunday sale and the 00:30 Monday sale share one UTC date, and each is charged by the
    /// agreement of its own Sydney business date.
    /// </summary>
    [Fact]
    public async Task Switching_from_percentage_to_per_transaction_is_resolved_by_each_sales_business_date()
    {
        await using var connection = await CreateSqliteAsync();
        await using (var seed = Context(connection))
        {
            seed.SiteCommissionAgreements.AddRange(
                PercentageAgreement(0.10m, new DateTime(2026, 1, 1), Sunday),
                PerTransactionAgreement(0.20m, Monday, null));
            seed.NayaxSales.Add(Sale(1, SundayNightUtc, 5m));
            seed.NayaxSales.Add(Sale(2, MondayMorningUtc, 5m));
            await seed.SaveChangesAsync();
        }

        await using var db = Context(connection);
        var commissions = SiteCommissions(db);
        var sunday = Assert.Single((await commissions.Handle(Sunday, Sunday, null, CancellationToken.None)).Rows);
        var monday = Assert.Single((await commissions.Handle(Monday, Monday, null, CancellationToken.None)).Rows);
        var both = Assert.Single((await commissions.Handle(Sunday, Monday, null, CancellationToken.None)).Rows);

        Assert.Equal(0.50m, sunday.CommissionDue);
        Assert.Equal(0, sunday.ChargedTransactionCount);
        Assert.Equal(0.20m, monday.CommissionDue);
        Assert.Equal(1, monday.ChargedTransactionCount);
        Assert.Equal(0.70m, both.CommissionDue);
        Assert.True(both.UsesMultipleRates);

        var transactions = await Transactions(db).Handle(
            new TransactionSalesFilterDto(From: Sunday, To: Monday), CancellationToken.None);
        var sundayRow = Assert.Single(transactions.Rows, x => x.TransactionId == 1);
        var mondayRow = Assert.Single(transactions.Rows, x => x.TransactionId == 2);
        Assert.Equal(0.50m, sundayRow.CommissionAmount);
        Assert.Equal("Percentage", sundayRow.CommissionType);
        Assert.Equal(0.10m, sundayRow.CommissionRate);
        Assert.Equal(0.20m, mondayRow.CommissionAmount);
        Assert.Equal("PerTransaction", mondayRow.CommissionType);
        Assert.Null(mondayRow.CommissionRate);
    }

    [Fact]
    public async Task An_existing_ten_percent_agreement_on_a_thousand_dollars_still_owes_one_hundred()
    {
        await using var connection = await CreateSqliteAsync();
        await using (var seed = Context(connection))
        {
            seed.SiteCommissionAgreements.Add(PercentageAgreement(0.10m, new DateTime(2026, 1, 1), null));
            seed.NayaxSales.AddRange(Sales(1, 100, MondayMorningUtc, 10m));
            await seed.SaveChangesAsync();
        }

        await using var db = Context(connection);
        var row = Assert.Single((await SiteCommissions(db).Handle(Monday, Monday, null, CancellationToken.None)).Rows);
        var machines = await Machines(db, SiteCommissions(db)).Handle(Filter(Monday), CancellationToken.None);

        Assert.Equal(100m, row.CommissionDue);
        Assert.Equal(1000m, row.EligibleSales);
        Assert.Equal(0.10m, row.CommissionRate);
        Assert.Equal(CommissionBasis.GrossSales, row.Basis);
        Assert.Equal(CommissionType.Percentage, row.CommissionType);
        Assert.Null(row.AmountPerTransaction);
        Assert.Equal(0, row.ChargedTransactionCount);
        Assert.Equal(0.10m, Assert.Single(row.Machines).SinglePercentageRate);
        var machine = Assert.Single(machines.Rows);
        Assert.Equal(0.10m, machine.CommissionPercent);
        Assert.Equal(100m, machine.SiteCommission);
    }

    [Fact]
    public async Task The_transactions_report_and_its_export_charge_and_show_the_amount_per_transaction()
    {
        await using var connection = await CreateSqliteAsync();
        await using (var seed = Context(connection))
        {
            seed.SiteCommissionAgreements.Add(PerTransactionAgreement(0.30m, new DateTime(2026, 1, 1), null));
            seed.NayaxSales.AddRange(Sales(1, 3, MondayMorningUtc, 2m, cost: 1m));
            seed.NayaxSales.Add(Sale(10, MondayMorningUtc, 2m, cost: 1m, paymentMethod: "Cash"));
            seed.NayaxSales.Add(Sale(11, MondayMorningUtc, 2m, cost: 1m, status: NayaxTransactionStatusIds.CancelledOrDeclined26));
            await seed.SaveChangesAsync();
        }

        await using var db = Context(connection);
        var report = await Transactions(db).Handle(new TransactionSalesFilterDto(From: Monday, To: Monday), CancellationToken.None);

        Assert.Equal(1.20m, report.Totals.CommissionAmount);
        var cash = Assert.Single(report.Rows, x => x.TransactionId == 10);
        Assert.Equal(0.30m, cash.CommissionAmount);
        Assert.Equal("PerTransaction", cash.CommissionType);
        Assert.Equal(0.30m, cash.AmountPerTransaction);
        Assert.Null(cash.CommissionRate);
        Assert.Null(cash.CommissionBasis);
        Assert.Equal(4, report.Rows.Count);

        // Asked for every status, the cancelled sale is still charged nothing.
        var everyStatus = await Transactions(db).Handle(
            new TransactionSalesFilterDto(From: Monday, To: Monday, Status: "all"), CancellationToken.None);
        Assert.DoesNotContain(everyStatus.Rows, x => x.TransactionId == 11 && x.CommissionAmount > 0m);
        Assert.Equal(1.20m, everyStatus.Rows.Sum(x => x.CommissionAmount ?? 0m));

        var table = await Exports(db).Handle("transactions", new TransactionSalesFilterDto(From: Monday, To: Monday), CancellationToken.None);
        var header = table.Rows[0].ToList();
        var rateColumn = header.IndexOf("CommissionRate");
        Assert.Equal("CommissionType", header[rateColumn + 1]);
        Assert.Equal("AmountPerTransaction", header[rateColumn + 2]);
        var cashRow = table.Rows.Skip(1).Single(row => row[header.IndexOf("TransactionId")] == "10");
        Assert.Equal(string.Empty, cashRow[rateColumn]);
        Assert.Equal("PerTransaction", cashRow[rateColumn + 1]);
        Assert.Equal("0.3", cashRow[rateColumn + 2]);
        Assert.Equal("0.3", cashRow[header.IndexOf("CommissionAmount")]);
    }

    [Fact]
    public async Task Bookkeeping_and_the_reports_dashboard_subtract_the_per_transaction_commission()
    {
        await using var connection = await CreateSqliteAsync();
        await using (var seed = Context(connection))
        {
            seed.SiteCommissionAgreements.Add(PerTransactionAgreement(0.30m, new DateTime(2026, 1, 1), null));
            seed.NayaxSales.AddRange(Sales(1, 4, MondayMorningUtc, 2m, cost: 1m));
            seed.NayaxSales.Add(Sale(10, MondayMorningUtc, 2m, cost: 1m, paymentMethod: "Cash"));
            await seed.SaveChangesAsync();
        }

        await using var db = Context(connection);
        var bookkeeping = await Bookkeeping(db, SiteCommissions(db)).Handle(Filter(Monday), CancellationToken.None);
        var dashboard = await Dashboard(db, SiteCommissions(db)).Handle(Filter(Monday), CancellationToken.None);

        Assert.Equal(1.50m, bookkeeping.SiteCommission);
        Assert.Equal(1.50m, dashboard.SiteCommission);
    }

    [Fact]
    public async Task Machine_profitability_charges_per_transaction_and_never_shows_a_made_up_percentage()
    {
        await using var connection = await CreateSqliteAsync();
        await using (var seed = Context(connection))
        {
            seed.SiteCommissionAgreements.Add(PerTransactionAgreement(0.30m, new DateTime(2026, 1, 1), null));
            seed.NayaxSales.AddRange(Sales(1, 5, MondayMorningUtc, 2m, cost: 1m));
            foreach (var source in new[] { ProviderDataSource.SalesSync, ProviderDataSource.SettlementImport })
                seed.ProviderDataCoverages.Add(new ProviderDataCoverage
                {
                    Provider = ExternalProvider.Nayax,
                    Source = source,
                    FromUtc = new DateTime(2026, 10, 1, 0, 0, 0, DateTimeKind.Utc),
                    ToUtc = new DateTime(2026, 10, 8, 0, 0, 0, DateTimeKind.Utc),
                    RecordedAtUtc = new DateTime(2026, 10, 8, 0, 0, 0, DateTimeKind.Utc),
                });
            await seed.SaveChangesAsync();
        }

        await using var db = Context(connection);
        var report = await Machines(db, SiteCommissions(db)).Handle(Filter(Monday), CancellationToken.None);

        var row = Assert.Single(report.Rows);
        Assert.Equal(1.50m, row.SiteCommission);
        Assert.Null(row.CommissionPercent);

        var table = await Exports(db, SiteCommissions(db)).Handle("machine-profitability", Filter(Monday), CancellationToken.None);
        var header = table.Rows[0].ToList();
        Assert.Equal(string.Empty, table.Rows[1][header.IndexOf("CommissionPercent")]);
        Assert.Equal(1.50m, decimal.Parse(table.Rows[1][header.IndexOf("SiteCommission")], System.Globalization.CultureInfo.InvariantCulture));
    }

    [Fact]
    public async Task A_machine_charged_by_two_percentage_agreements_has_no_single_percentage()
    {
        await using var connection = await CreateSqliteAsync();
        await using (var seed = Context(connection))
        {
            seed.SiteCommissionAgreements.AddRange(
                PercentageAgreement(0.10m, new DateTime(2026, 1, 1), Sunday),
                PercentageAgreement(0.12m, Monday, null));
            seed.NayaxSales.Add(Sale(1, SundayNightUtc, 10m, cost: 1m));
            seed.NayaxSales.Add(Sale(2, MondayMorningUtc, 10m, cost: 1m));
            await seed.SaveChangesAsync();
        }

        await using var db = Context(connection);
        var report = await Machines(db, SiteCommissions(db)).Handle(
            new ReportingFilterDto(From: Sunday, To: Monday), CancellationToken.None);

        var row = Assert.Single(report.Rows);
        Assert.Equal(2.20m, row.SiteCommission);
        Assert.Null(row.CommissionPercent);
    }

    [Fact]
    public async Task A_per_transaction_agreement_is_stored_and_listed_with_its_amount_and_no_rate_or_basis()
    {
        await using var connection = await CreateSqliteAsync();
        await using (var db = Context(connection))
        {
            var added = await new SaveSiteCommissionAgreement(new EfSiteCommissionStore(db)).Handle(
                new SaveSiteCommissionAgreementInput(
                    SiteId, new DateTime(2027, 1, 1), null, null, CommissionFrequency.Monthly, null, null,
                    CommissionType.PerTransaction, 0.20m),
                CancellationToken.None);

            Assert.Equal(CommissionType.PerTransaction, added.CommissionType);
            Assert.Equal(0.20m, added.AmountPerTransaction);
            Assert.Null(added.CommissionRate);
            Assert.Null(added.Basis);
        }

        await using var read = Context(connection);
        var listed = Assert.Single(await new GetSiteCommissionAgreements(new EfSiteCommissionStore(read)).Handle(SiteId, CancellationToken.None));
        Assert.Equal(CommissionType.PerTransaction, listed.CommissionType);
        Assert.Equal(0.20m, listed.AmountPerTransaction);
        Assert.Null(listed.CommissionRate);
        Assert.Null(listed.Basis);
    }

    [Fact]
    public async Task The_site_products_estimate_subtracts_the_amount_per_transaction_from_each_card_sale()
    {
        await using var connection = await CreateSqliteAsync();
        await using (var seed = Context(connection))
        {
            seed.SiteCommissionAgreements.Add(PerTransactionAgreement(0.30m, new DateTime(2026, 1, 1), null));
            await seed.SaveChangesAsync();
        }

        await using var db = Context(connection);
        var resolution = await new EfSiteFactsStore(db).ResolveCardCommissionAsync(
            SiteId, Monday, [2.50m, 4m], CancellationToken.None);

        Assert.False(resolution.ConfigurationUnavailable);
        Assert.Equal(0.30m, resolution.CommissionAmountByRetailPrice[2.50m]);
        Assert.Equal(0.30m, resolution.CommissionAmountByRetailPrice[4m]);

        var priced = Assert.Single(SiteProductPricingPolicy.Calculate(
            [new SiteProductPriceFact(1, 2.50m, resolution.CommissionAmountByRetailPrice[2.50m], 5, 0)],
            new Dictionary<long, SiteProductCostBasis> { [1] = new("Chips", 1m, true) },
            feeExGst: 0.20m,
            commissionConfigurationUnavailable: false));
        // $2.50 - $0.30 commission - $1.00 cost - $0.22 fee including GST.
        Assert.Equal(0.98m, priced.EstimatedCardProfit);
    }

    [Fact]
    public async Task A_second_machine_of_the_same_site_is_counted_on_its_own_row()
    {
        await using var connection = await CreateSqliteAsync();
        await using (var seed = Context(connection))
        {
            seed.SiteCommissionAgreements.Add(PerTransactionAgreement(0.10m, new DateTime(2026, 1, 1), null));
            seed.NayaxSales.AddRange(Sales(1, 7, MondayMorningUtc, 2m));
            seed.NayaxSales.AddRange(Sales(101, 3, MondayMorningUtc, 2m, machineId: OtherMachineId));
            await seed.SaveChangesAsync();
        }

        await using var db = Context(connection);
        var row = Assert.Single((await SiteCommissions(db, MachineId, OtherMachineId)
            .Handle(Monday, Monday, null, CancellationToken.None)).Rows);

        Assert.Equal(1.00m, row.CommissionDue);
        Assert.Equal(10, row.ChargedTransactionCount);
        Assert.Equal(7, Assert.Single(row.Machines, x => x.MachineId == MachineId).ChargedTransactionCount);
        Assert.Equal(3, Assert.Single(row.Machines, x => x.MachineId == OtherMachineId).ChargedTransactionCount);
        Assert.Equal(0.30m, Assert.Single(row.Machines, x => x.MachineId == OtherMachineId).CommissionDue);
    }

    /// <summary>
    /// A site with no agreement owes a valid zero, and has no rate: Machine Profitability shows the
    /// zero commission amount and no percentage, in the response and as an empty export cell - with
    /// full provider coverage and without it, where an empty percentage must not be mistaken for an
    /// unmeasured figure.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_machine_whose_site_has_no_agreement_owes_zero_and_shows_no_percentage(bool fullCoverage)
    {
        await using var connection = await CreateSqliteAsync();
        await using (var seed = Context(connection))
        {
            seed.NayaxSales.AddRange(Sales(1, 5, MondayMorningUtc, 2m, cost: 1m));
            if (fullCoverage)
                foreach (var source in new[] { ProviderDataSource.SalesSync, ProviderDataSource.SettlementImport })
                    seed.ProviderDataCoverages.Add(new ProviderDataCoverage
                    {
                        Provider = ExternalProvider.Nayax,
                        Source = source,
                        FromUtc = new DateTime(2026, 10, 1, 0, 0, 0, DateTimeKind.Utc),
                        ToUtc = new DateTime(2026, 10, 8, 0, 0, 0, DateTimeKind.Utc),
                        RecordedAtUtc = new DateTime(2026, 10, 8, 0, 0, 0, DateTimeKind.Utc),
                    });
            await seed.SaveChangesAsync();
        }

        await using var db = Context(connection);
        var site = Assert.Single((await SiteCommissions(db).Handle(Monday, Monday, null, CancellationToken.None)).Rows);
        var report = await Machines(db, SiteCommissions(db)).Handle(Filter(Monday), CancellationToken.None);

        Assert.Equal(0m, site.CommissionDue);
        Assert.False(site.HasConfigurationGap);
        Assert.Null(Assert.Single(site.Machines).SinglePercentageRate);
        var row = Assert.Single(report.Rows);
        Assert.Equal(0m, row.SiteCommission);
        Assert.Null(row.CommissionPercent);

        var table = await Exports(db, SiteCommissions(db)).Handle("machine-profitability", Filter(Monday), CancellationToken.None);
        var header = table.Rows[0].ToList();
        Assert.Equal(string.Empty, table.Rows[1][header.IndexOf("CommissionPercent")]);
    }

    private static ReportingFilterDto Filter(DateTime businessDate) => new(From: businessDate, To: businessDate);

    private static SiteCommissionAgreement PerTransactionAgreement(decimal amount, DateTime from, DateTime? to) => new()
    {
        SiteId = SiteId,
        EffectiveFrom = from,
        EffectiveTo = to,
        CommissionType = CommissionType.PerTransaction,
        CommissionRate = null,
        Basis = null,
        AmountPerTransaction = amount,
        Frequency = CommissionFrequency.Monthly,
    };

    private static SiteCommissionAgreement PercentageAgreement(decimal rate, DateTime from, DateTime? to) => new()
    {
        SiteId = SiteId,
        EffectiveFrom = from,
        EffectiveTo = to,
        CommissionRate = rate,
        Basis = CommissionBasis.GrossSales,
        Frequency = CommissionFrequency.Monthly,
    };

    private static IEnumerable<NayaxSales> Sales(
        long firstTransactionId, int count, DateTime instantUtc, decimal value, decimal? cost = null,
        int status = NayaxTransactionStatusIds.Completed, string paymentMethod = "Credit Card", long machineId = MachineId) =>
        Enumerable.Range(0, count).Select(offset =>
            Sale(firstTransactionId + offset, instantUtc, value, cost, status, paymentMethod, machineId));

    private static NayaxSales Sale(
        long transactionId, DateTime instantUtc, decimal value, decimal? cost = null,
        int status = NayaxTransactionStatusIds.Completed, string paymentMethod = "Credit Card", long machineId = MachineId) => new()
        {
            TransactionID = transactionId,
            MachineID = machineId,
            SettlementValue = value,
            PaymentMethod = paymentMethod,
            MachineAuthorizationTime = instantUtc,
            TransactionStatusId = status,
            CostOfGoodsSold = cost,
        };

    private static IGetSiteCommissionReport SiteCommissions(AppDbContext db, params long[] machineIds) =>
        new GetSiteCommissionReport(
            Fleet(machineIds.Length == 0 ? [MachineId] : machineIds),
            new EfSiteCommissionStore(db), new SiteNameResolver(), Sydney);

    private static INayaxLynxClient Fleet(params long[] machineIds)
    {
        var nayax = new Mock<INayaxLynxClient>();
        nayax.Setup(x => x.GetMachinesAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(machineIds.Select(id => new NayaxMachine { MachineID = id, CustomerID = SiteId }).ToList());
        return nayax.Object;
    }

    private static GetBookkeepingReport Bookkeeping(AppDbContext db, IGetSiteCommissionReport commissions) =>
        new(new EfBookkeepingReportFactsProvider(
            db, TestFinancialUseCases.ProcessingFees(db, Sydney), commissions, Sydney));

    private static GetDailyReport Daily(AppDbContext db) =>
        new(new EfDailyReportFactsProvider(db, TestFinancialUseCases.ProcessingFees(db, Sydney), Sydney));

    private static GetGstAccountingAid Gst(AppDbContext db, IGetSiteCommissionReport commissions) =>
        new(Bookkeeping(db, commissions), new EfGstReportFactsProvider(db));

    private static GetProductProfitabilityReport Products(AppDbContext db) =>
        new(new EfProductProfitabilityReportFactsProvider(db, Sydney), new EfProductPurchaseCostFactsProvider(db));

    private static GetMachineProfitabilityReport Machines(AppDbContext db, IGetSiteCommissionReport commissions) =>
        new(new EfMachineProfitabilityReportFactsProvider(
            db, TestFinancialUseCases.ProcessingFees(db, Sydney), commissions, Sydney));

    private static GetTransactionSalesReport Transactions(AppDbContext db) =>
        new(new EfTransactionSalesReportFactsProvider(db, Sydney, Fleet(MachineId)));

    private static GetDashboardReport Dashboard(AppDbContext db, IGetSiteCommissionReport commissions) =>
        new(Bookkeeping(db, commissions), Products(db),
            new EfDashboardReportFactsProvider(db, commissions, Sydney));

    private static GetReconciliationReport Reconciliation(AppDbContext db) =>
        new(new EfReconciliationReportFactsProvider(db, Sydney));

    private static GetReportExportRows Exports(AppDbContext db, IGetSiteCommissionReport? commissions = null)
    {
        commissions ??= SiteCommissions(db);
        return new(Bookkeeping(db, commissions), Daily(db), Reconciliation(db), Machines(db, commissions),
            Products(db), Gst(db, commissions),
            InventoryApi.Tests.Application.Reporting.Gst.FakeGstRegistrationStore.BasSummary(Gst(db, commissions)),
            Dashboard(db, commissions), Transactions(db));
    }

    private static async Task<SqliteConnection> CreateSqliteAsync()
    {
        var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var setup = Context(connection);
        await setup.Database.EnsureCreatedAsync();
        return connection;
    }

    private static AppDbContext Context(SqliteConnection connection) =>
        TestAppDbContext.Unrestricted(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options);
}
