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
/// Issue #1421: a site that owes commission to more than one party at the same time - $0.10 per
/// transaction to JNV Vending and $0.20 to the site itself, both subtracted. Every consumer sums the
/// covering agreements, and nothing multiplies a sale: the figures below are asked of the Commission
/// report, the Transactions report, bookkeeping, the reports dashboard, the machine dashboard, the
/// site products estimate and the Commission report's own export over the same relational SQLite
/// data, with the real <c>Australia/Sydney</c> business calendar.
/// </summary>
public class MultiPartySiteCommissionTests
{
    /// <summary>
    /// 03:00 UTC on Monday 5 October 2026 is 14:00 the same day in Sydney (AEDT, +11), so the
    /// dashboard's "today" is Monday's business day - the day every sale below is authorised on.
    /// </summary>
    private static readonly FixedSydneyTime SydneyTime = new(new DateTime(2026, 10, 5, 3, 0, 0, DateTimeKind.Utc));

    private static readonly IBusinessCalendar Sydney = SydneyTime.Calendar;

    private static readonly DateTime Monday = new(2026, 10, 5);
    private static readonly DateTime Sunday = new(2026, 10, 4);
    private static readonly DateTime Tuesday = new(2026, 10, 6);
    private static readonly DateTime Wednesday = new(2026, 10, 7);

    private const long MachineId = 10;
    private const long SiteId = 91;
    private const string Jnv = "JNV Vending";

    /// <summary>00:30 Monday 5 October 2026 in Sydney (AEDT, +11) - 13:30Z on Sunday.</summary>
    private static readonly DateTime MondayMorningUtc = new(2026, 10, 4, 13, 30, 0, DateTimeKind.Utc);

    /// <summary>00:30 Tuesday 6 October 2026 in Sydney.</summary>
    private static readonly DateTime TuesdayMorningUtc = new(2026, 10, 5, 13, 30, 0, DateTimeKind.Utc);

    /// <summary>00:30 Wednesday 7 October 2026 in Sydney.</summary>
    private static readonly DateTime WednesdayMorningUtc = new(2026, 10, 6, 13, 30, 0, DateTimeKind.Utc);

    private static readonly DateTime Thursday = new(2026, 10, 8);
    private static readonly DateTime Friday = new(2026, 10, 9);

    /// <summary>00:30 Thursday 8 October 2026 in Sydney.</summary>
    private static readonly DateTime ThursdayMorningUtc = new(2026, 10, 7, 13, 30, 0, DateTimeKind.Utc);

    /// <summary>00:30 Friday 9 October 2026 in Sydney.</summary>
    private static readonly DateTime FridayMorningUtc = new(2026, 10, 8, 13, 30, 0, DateTimeKind.Utc);

    /// <summary>
    /// The issue's volume case: 1,000 completed sales worth $4,000, JNV Vending at $0.10 and the site
    /// at $0.20 per transaction. The sales are counted once - 1,000 transactions and $4,000 gross,
    /// never 2,000 or $8,000 - and only commission is summed.
    /// </summary>
    [Fact]
    public async Task A_thousand_sales_with_two_parties_are_counted_once_and_only_commission_is_summed()
    {
        await using var connection = await CreateSqliteAsync();
        await using (var seed = Context(connection))
        {
            seed.SiteCommissionAgreements.AddRange(
                PerTransaction(0.10m, Jnv),
                PerTransaction(0.20m, null));
            seed.NayaxSales.AddRange(Sales(1, 1000, MondayMorningUtc, 4m));
            await seed.SaveChangesAsync();
        }

        await using var db = Context(connection);
        var row = Assert.Single((await SiteCommissions(db).Handle(Monday, Monday, null, CancellationToken.None)).Rows);

        Assert.Equal(1000, Assert.Single(row.Machines).TransactionCount);
        Assert.Equal(1000, row.ChargedTransactionCount);
        Assert.Equal(4000m, row.GrossSales);
        Assert.Equal(4000m, row.CardSales);
        Assert.Equal(0m, row.CashSales);
        Assert.Equal(300m, row.CommissionDue);
        Assert.Equal(300m, Assert.Single(row.Machines).CommissionDue);
        Assert.Equal(100m, Party(row, Jnv).CommissionDue);
        Assert.Equal(200m, Party(row, "Site").CommissionDue);
        Assert.Equal(row.CommissionDue, row.Parties.Sum(party => party.CommissionDue));
        Assert.False(row.HasConfigurationGap);
        Assert.False(row.HasOverlap);
    }

    /// <summary>
    /// The issue's worked example: 7 completed sales, $0.10 to JNV Vending and $0.20 to the site,
    /// $2.10 due - $0.70 and $1.40 by party.
    /// </summary>
    [Fact]
    public async Task Seven_sales_owe_two_dollars_ten_split_seventy_cents_and_a_dollar_forty()
    {
        await using var connection = await CreateSqliteAsync();
        await using (var seed = Context(connection))
        {
            seed.SiteCommissionAgreements.AddRange(
                PerTransaction(0.10m, Jnv),
                PerTransaction(0.20m, null));
            seed.NayaxSales.AddRange(Sales(1, 7, MondayMorningUtc, 2.50m));
            await seed.SaveChangesAsync();
        }

        await using var db = Context(connection);
        var row = Assert.Single((await SiteCommissions(db).Handle(Monday, Monday, null, CancellationToken.None)).Rows);

        Assert.Equal(2.10m, row.CommissionDue);
        Assert.Equal(0.70m, Party(row, Jnv).CommissionDue);
        Assert.Equal(1.40m, Party(row, "Site").CommissionDue);
        Assert.Equal(7, Party(row, Jnv).ChargedTransactionCount);
        Assert.Equal(7, Party(row, "Site").ChargedTransactionCount);
        Assert.Equal(CommissionType.PerTransaction, Party(row, Jnv).CommissionType);
        Assert.Equal(0.10m, Party(row, Jnv).AmountPerTransaction);
        Assert.Null(Party(row, Jnv).CommissionRate);
        // The site itself is reported first, and the named parties after it by name.
        Assert.Equal(["Site", Jnv], row.Parties.Select(party => party.PaidTo));
        // Two parties are two sets of terms, so the one rate or amount the site row displays is
        // flagged as representative - the same answer two rates in one period have always had.
        Assert.True(row.UsesMultipleRates);
        Assert.Contains("the displayed rate or amount is representative", row.DataQuality);
    }

    /// <summary>100 sales x ($0.10 + $0.20) = $30.</summary>
    [Fact]
    public async Task One_hundred_sales_at_ten_and_twenty_cents_owe_thirty_dollars()
    {
        await using var connection = await CreateSqliteAsync();
        await using (var seed = Context(connection))
        {
            seed.SiteCommissionAgreements.AddRange(
                PerTransaction(0.10m, Jnv),
                PerTransaction(0.20m, null));
            seed.NayaxSales.AddRange(Sales(1, 100, MondayMorningUtc, 2m));
            await seed.SaveChangesAsync();
        }

        await using var db = Context(connection);
        var row = Assert.Single((await SiteCommissions(db).Handle(Monday, Monday, null, CancellationToken.None)).Rows);

        Assert.Equal(30m, row.CommissionDue);
        Assert.Equal(100, row.ChargedTransactionCount);
    }

    /// <summary>
    /// 100 sales worth $400, the site paid 10% and JNV $0.10 per transaction: $40 + $10 = $50, and
    /// the two kinds of agreement are summed as readily as two of a kind.
    /// </summary>
    [Fact]
    public async Task A_percentage_site_party_and_a_per_transaction_named_party_owe_fifty_dollars()
    {
        await using var connection = await CreateSqliteAsync();
        await using (var seed = Context(connection))
        {
            seed.SiteCommissionAgreements.AddRange(
                Percentage(0.10m, null),
                PerTransaction(0.10m, Jnv));
            seed.NayaxSales.AddRange(Sales(1, 100, MondayMorningUtc, 4m));
            await seed.SaveChangesAsync();
        }

        await using var db = Context(connection);
        var row = Assert.Single((await SiteCommissions(db).Handle(Monday, Monday, null, CancellationToken.None)).Rows);

        Assert.Equal(50m, row.CommissionDue);
        Assert.Equal(40m, Party(row, "Site").CommissionDue);
        Assert.Equal(10m, Party(row, Jnv).CommissionDue);
        Assert.Equal(400m, Party(row, "Site").EligibleSales);
        // The site row keeps showing the site's own terms, and its commissionable sales stay the
        // site's sales - never twice them.
        Assert.Equal(0.10m, row.CommissionRate);
        Assert.Equal(CommissionBasis.GrossSales, row.Basis);
        Assert.Equal(400m, row.EligibleSales);
        Assert.Equal(400m, row.GrossSales);
    }

    /// <summary>
    /// JNV's agreement ended and the site's $0.20 continues: 100 later sales owe $20, and JNV being
    /// finished is not a configuration gap.
    /// </summary>
    [Fact]
    public async Task After_a_named_partys_agreement_ended_only_the_site_is_paid()
    {
        await using var connection = await CreateSqliteAsync();
        await using (var seed = Context(connection))
        {
            seed.SiteCommissionAgreements.AddRange(
                PerTransaction(0.10m, Jnv, to: Sunday),
                PerTransaction(0.20m, null));
            seed.NayaxSales.AddRange(Sales(1, 100, MondayMorningUtc, 2m));
            await seed.SaveChangesAsync();
        }

        await using var db = Context(connection);
        var row = Assert.Single((await SiteCommissions(db).Handle(Monday, Monday, null, CancellationToken.None)).Rows);

        Assert.Equal(20m, row.CommissionDue);
        Assert.Equal("Site", Assert.Single(row.Parties).PaidTo);
        Assert.False(row.HasConfigurationGap);
        Assert.False(row.HasOverlap);
    }

    /// <summary>
    /// A named party that starts in March leaves January and February a valid zero for it, while the
    /// site's own percentage agreement is charged as it always was.
    /// </summary>
    [Fact]
    public async Task A_named_party_that_starts_later_leaves_the_earlier_dates_a_valid_zero()
    {
        await using var connection = await CreateSqliteAsync();
        await using (var seed = Context(connection))
        {
            seed.SiteCommissionAgreements.AddRange(
                Percentage(0.10m, null),
                PerTransaction(0.10m, Jnv, from: new DateTime(2026, 11, 1)));
            seed.NayaxSales.AddRange(Sales(1, 10, MondayMorningUtc, 2m));
            await seed.SaveChangesAsync();
        }

        await using var db = Context(connection);
        var row = Assert.Single((await SiteCommissions(db).Handle(Monday, Monday, null, CancellationToken.None)).Rows);

        Assert.Equal(2m, row.CommissionDue);
        Assert.Equal("Site", Assert.Single(row.Parties).PaidTo);
        Assert.False(row.HasConfigurationGap);
        Assert.Null(row.DataQuality);
    }

    /// <summary>
    /// An uncovered date between two of one party's agreements is a configuration gap, and the other
    /// party's figures are still calculated - the gap says the total is provisional, it does not
    /// delete the commission that is certain.
    /// </summary>
    [Fact]
    public async Task A_gap_for_one_party_is_reported_while_the_other_party_is_still_charged()
    {
        await using var connection = await CreateSqliteAsync();
        await using (var seed = Context(connection))
        {
            seed.SiteCommissionAgreements.AddRange(
                PerTransaction(0.20m, null),
                PerTransaction(0.10m, Jnv, to: new DateTime(2026, 9, 30)),
                PerTransaction(0.15m, Jnv, from: new DateTime(2026, 11, 1)));
            seed.NayaxSales.AddRange(Sales(1, 10, MondayMorningUtc, 2m));
            await seed.SaveChangesAsync();
        }

        await using var db = Context(connection);
        var row = Assert.Single((await SiteCommissions(db).Handle(Monday, Monday, null, CancellationToken.None)).Rows);

        Assert.True(row.HasConfigurationGap);
        Assert.Equal(2m, row.CommissionDue);
        Assert.Contains("do not cover one or more sales", row.DataQuality);
        // The site's own amount is complete and says so: one party's gap never makes another's
        // subtotal partial.
        var site = Assert.Single(row.Parties);
        Assert.Equal("Site", site.PaidTo);
        Assert.True(site.IsComplete);
        Assert.Null(site.DataQuality);
        // JNV charged no sale in the period, so it has no breakdown row to be flagged on - and the
        // site's own diagnostics name it, so a reader is still told whose coverage is missing.
        Assert.Contains("Incomplete commission coverage affects JNV Vending.", row.DataQuality);
    }

    /// <summary>
    /// The owner's reproduction of 21 December 2026: one sale a day for three days, the site paid
    /// $0.20 throughout and JNV Vending $0.10 on days 1 and 3 only. The site's $0.60 is complete, JNV's
    /// $0.20 is partial and the $0.80 site total is provisional - and the file says the same.
    /// </summary>
    [Fact]
    public async Task A_partys_gap_marks_its_own_subtotal_partial_and_leaves_the_other_party_complete()
    {
        await using var connection = await CreateSqliteAsync();
        await using (var seed = Context(connection))
        {
            seed.SiteCommissionAgreements.AddRange(
                PerTransaction(0.20m, null),
                PerTransaction(0.10m, Jnv, from: Monday, to: Monday),
                PerTransaction(0.10m, Jnv, from: Wednesday));
            seed.NayaxSales.AddRange(
                Sale(1, MondayMorningUtc, 2m),
                Sale(2, TuesdayMorningUtc, 2m),
                Sale(3, WednesdayMorningUtc, 2m));
            await seed.SaveChangesAsync();
        }

        await using var db = Context(connection);
        var row = Assert.Single(
            (await SiteCommissions(db).Handle(Monday, Wednesday, null, CancellationToken.None)).Rows);

        Assert.Equal(0.80m, row.CommissionDue);
        Assert.Equal(row.CommissionDue, row.Parties.Sum(party => party.CommissionDue));
        // The combined figure stays provisional, exactly as it did before the per-party warning
        // existed: the guard on a combined amount is not relaxed by naming the party.
        Assert.True(row.HasConfigurationGap);
        Assert.False(row.HasOverlap);

        var site = Party(row, "Site");
        Assert.Equal(0.60m, site.CommissionDue);
        Assert.True(site.IsComplete);
        Assert.False(site.HasConfigurationGap);
        Assert.Null(site.DataQuality);

        var jnv = Party(row, Jnv);
        Assert.Equal(0.20m, jnv.CommissionDue);
        Assert.False(jnv.IsComplete);
        Assert.True(jnv.HasConfigurationGap);
        Assert.False(jnv.HasOverlap);
        Assert.Equal(SiteCommissionPartyReportRow.ConfigurationGapWarning, jnv.DataQuality);
        Assert.Contains("Incomplete commission coverage affects JNV Vending.", row.DataQuality);

        var table = await new GetSiteCommissionExportRows(SiteCommissions(db))
            .Handle(Monday, Wednesday, null, CancellationToken.None);
        var header = table.Rows[0].ToList();
        string Cell(IReadOnlyList<string> exported, string column) => exported[header.IndexOf(column)];

        var sitePartyLine = Assert.Single(
            table.Rows.Skip(1),
            exported => Cell(exported, "Line") == GetSiteCommissionExportRows.PartyLine
                && Cell(exported, "PaidTo") == "Site");
        Assert.Equal(string.Empty, Cell(sitePartyLine, "DataQuality"));
        Assert.Equal("0.6", Cell(sitePartyLine, "CommissionDue"));

        var jnvPartyLine = Assert.Single(
            table.Rows.Skip(1),
            exported => Cell(exported, "Line") == GetSiteCommissionExportRows.PartyLine
                && Cell(exported, "PaidTo") == Jnv);
        Assert.Equal(SiteCommissionPartyReportRow.ConfigurationGapWarning, Cell(jnvPartyLine, "DataQuality"));
        Assert.Equal("0.2", Cell(jnvPartyLine, "CommissionDue"));
    }

    /// <summary>
    /// The same rule for an overlap, over a period that is partly covered and partly ambiguous: JNV's
    /// second agreement starts on day 3 while its first is still open, so JNV charges days 1 and 2 and
    /// nothing on day 3, and only JNV's own subtotal is marked partial.
    /// </summary>
    [Fact]
    public async Task A_partys_overlap_marks_only_its_own_subtotal_partial()
    {
        await using var connection = await CreateSqliteAsync();
        await using (var seed = Context(connection))
        {
            seed.SiteCommissionAgreements.AddRange(
                PerTransaction(0.20m, null),
                PerTransaction(0.10m, Jnv),
                PerTransaction(0.15m, Jnv, from: Wednesday));
            seed.NayaxSales.AddRange(
                Sale(1, MondayMorningUtc, 2m),
                Sale(2, TuesdayMorningUtc, 2m),
                Sale(3, WednesdayMorningUtc, 2m));
            await seed.SaveChangesAsync();
        }

        await using var db = Context(connection);
        var row = Assert.Single(
            (await SiteCommissions(db).Handle(Monday, Wednesday, null, CancellationToken.None)).Rows);

        Assert.Equal(0.80m, row.CommissionDue);
        Assert.True(row.HasOverlap);
        Assert.False(row.HasConfigurationGap);

        var site = Party(row, "Site");
        Assert.Equal(0.60m, site.CommissionDue);
        Assert.True(site.IsComplete);

        var jnv = Party(row, Jnv);
        Assert.Equal(0.20m, jnv.CommissionDue);
        Assert.False(jnv.IsComplete);
        Assert.True(jnv.HasOverlap);
        Assert.False(jnv.HasConfigurationGap);
        Assert.Equal(SiteCommissionPartyReportRow.OverlapWarning, jnv.DataQuality);
        Assert.Contains("Incomplete commission coverage affects JNV Vending.", row.DataQuality);
    }

    /// <summary>
    /// Two agreements for one party over one date are still an overlap: that party charges nothing
    /// and the row is provisional, while the other party is charged.
    /// </summary>
    [Fact]
    public async Task Two_agreements_for_one_party_are_still_an_overlap()
    {
        await using var connection = await CreateSqliteAsync();
        await using (var seed = Context(connection))
        {
            seed.SiteCommissionAgreements.AddRange(
                PerTransaction(0.10m, Jnv),
                PerTransaction(0.15m, "jnv vending"),
                PerTransaction(0.20m, null));
            seed.NayaxSales.AddRange(Sales(1, 10, MondayMorningUtc, 2m));
            await seed.SaveChangesAsync();
        }

        await using var db = Context(connection);
        var row = Assert.Single((await SiteCommissions(db).Handle(Monday, Monday, null, CancellationToken.None)).Rows);

        Assert.True(row.HasOverlap);
        Assert.Equal(2m, row.CommissionDue);
        Assert.Equal("Site", Assert.Single(row.Parties).PaidTo);
        Assert.Contains("Overlapping commission agreements", row.DataQuality);
    }

    /// <summary>
    /// A Transactions report row covered by two agreements shows the total and says so, with no
    /// single rate, basis, type or amount; a row covered by one agreement is unchanged.
    /// </summary>
    [Fact]
    public async Task A_transactions_row_covered_by_two_agreements_shows_the_total_and_says_so()
    {
        await using var connection = await CreateSqliteAsync();
        await using (var seed = Context(connection))
        {
            seed.SiteCommissionAgreements.AddRange(
                Percentage(0.10m, null),
                PerTransaction(0.10m, Jnv, from: Monday));
            seed.NayaxSales.Add(Sale(1, MondayMorningUtc, 4m, cost: 1m));
            await seed.SaveChangesAsync();
        }

        await using var db = Context(connection);
        var report = await Transactions(db).Handle(
            new TransactionSalesFilterDto(From: Monday, To: Monday), CancellationToken.None);

        var row = Assert.Single(report.Rows);
        Assert.Equal(0.50m, row.CommissionAmount);
        Assert.True(row.HasMultipleCommissionAgreements);
        Assert.Null(row.CommissionRate);
        Assert.Null(row.CommissionBasis);
        Assert.Null(row.CommissionType);
        Assert.Null(row.AmountPerTransaction);
        Assert.Equal(0.50m, report.Totals.CommissionAmount);

        var table = await Exports(db).Handle(
            "transactions", new TransactionSalesFilterDto(From: Monday, To: Monday), CancellationToken.None);
        var header = table.Rows[0].ToList();
        Assert.Equal("True", table.Rows[1][header.IndexOf("MultipleCommissionAgreements")]);
        Assert.Equal(string.Empty, table.Rows[1][header.IndexOf("CommissionRate")]);
        Assert.Equal("0.5", table.Rows[1][header.IndexOf("CommissionAmount")]);
    }

    /// <summary>A row covered by exactly one agreement keeps every field it had.</summary>
    [Fact]
    public async Task A_transactions_row_covered_by_one_agreement_is_unchanged()
    {
        await using var connection = await CreateSqliteAsync();
        await using (var seed = Context(connection))
        {
            seed.SiteCommissionAgreements.Add(Percentage(0.10m, null));
            seed.NayaxSales.Add(Sale(1, MondayMorningUtc, 4m, cost: 1m));
            await seed.SaveChangesAsync();
        }

        await using var db = Context(connection);
        var report = await Transactions(db).Handle(
            new TransactionSalesFilterDto(From: Monday, To: Monday), CancellationToken.None);

        var row = Assert.Single(report.Rows);
        Assert.Equal(0.40m, row.CommissionAmount);
        Assert.False(row.HasMultipleCommissionAgreements);
        Assert.Equal(0.10m, row.CommissionRate);
        Assert.Equal("GrossSales", row.CommissionBasis);
        Assert.Equal("Percentage", row.CommissionType);
    }

    /// <summary>
    /// Bookkeeping, the reports dashboard and the machine dashboard all subtract both parties, once
    /// each: 5 completed sales of $2.00 owe $1.50 in total.
    /// </summary>
    [Fact]
    public async Task Every_money_report_subtracts_both_parties_once()
    {
        await using var connection = await CreateSqliteAsync();
        await using (var seed = Context(connection))
        {
            seed.SiteCommissionAgreements.AddRange(
                PerTransaction(0.10m, Jnv),
                PerTransaction(0.20m, null));
            seed.NayaxSales.AddRange(Sales(1, 5, MondayMorningUtc, 2m, cost: 1m));
            await seed.SaveChangesAsync();
        }

        await using var db = Context(connection);
        var bookkeeping = await Bookkeeping(db, SiteCommissions(db)).Handle(Filter(Monday), CancellationToken.None);
        var dashboard = await Dashboard(db, SiteCommissions(db)).Handle(Filter(Monday), CancellationToken.None);
        var machineDashboard = await new EfMachineDashboardFactsStore(
                db, TestFinancialUseCases.ProcessingFees(db, Sydney), Sydney)
            .GetFactsAsync(MachineId, SiteId, SydneyTime.Window, CancellationToken.None);

        Assert.Equal(1.50m, bookkeeping.SiteCommission);
        Assert.Equal(1.50m, dashboard.SiteCommission);
        // 5 x ($2.00 sale - $1.00 cost - $0.30 commission) = $3.50 before fees, with nothing
        // ambiguous or missing about the coverage.
        Assert.False(machineDashboard.Today.ProfitInputs.ResolutionUnavailable);
        Assert.Equal(3.50m, machineDashboard.Today.ProfitInputs.NetSalesBeforeFees);
        Assert.False(machineDashboard.StatusInputs.SiteCommissionCoverageAmbiguousOrMissing);
    }

    /// <summary>
    /// The site products estimate subtracts both parties from a card sale: $2.50 - $0.30 commission -
    /// $1.00 cost - $0.22 fee including GST.
    /// </summary>
    [Fact]
    public async Task The_site_products_estimate_subtracts_every_party()
    {
        await using var connection = await CreateSqliteAsync();
        await using (var seed = Context(connection))
        {
            seed.SiteCommissionAgreements.AddRange(
                PerTransaction(0.10m, Jnv),
                PerTransaction(0.20m, null));
            await seed.SaveChangesAsync();
        }

        await using var db = Context(connection);
        var resolution = await new EfSiteFactsStore(db).ResolveCardCommissionAsync(
            SiteId, Monday, [2.50m], CancellationToken.None);

        Assert.False(resolution.ConfigurationUnavailable);
        Assert.Equal(0.30m, resolution.CommissionAmountByRetailPrice[2.50m]);

        var priced = Assert.Single(SiteProductPricingPolicy.Calculate(
            [new SiteProductPriceFact(1, 2.50m, resolution.CommissionAmountByRetailPrice[2.50m], 5, 0)],
            new Dictionary<long, SiteProductCostBasis> { [1] = new("Chips", 1m, true) },
            feeExGst: 0.20m,
            commissionConfigurationUnavailable: false));
        Assert.Equal(0.98m, priced.EstimatedCardProfit);
    }

    /// <summary>
    /// The Commission report's export: one line per site with the figures it always had, and one line
    /// per party beside it. A party line carries no transaction, gross, card or cash figure, because
    /// those are the site's sales and are counted once.
    /// </summary>
    [Fact]
    public async Task The_export_carries_one_line_per_site_and_one_per_party()
    {
        await using var connection = await CreateSqliteAsync();
        await using (var seed = Context(connection))
        {
            seed.SiteCommissionAgreements.AddRange(
                PerTransaction(0.10m, Jnv),
                PerTransaction(0.20m, null));
            seed.NayaxSales.AddRange(Sales(1, 7, MondayMorningUtc, 2.50m));
            await seed.SaveChangesAsync();
        }

        await using var db = Context(connection);
        var table = await new GetSiteCommissionExportRows(SiteCommissions(db))
            .Handle(Monday, Monday, null, CancellationToken.None);

        var header = table.Rows[0].ToList();
        string Cell(IReadOnlyList<string> row, string column) => row[header.IndexOf(column)];
        Assert.Equal("Commission", table.SheetName);
        // The site total, each party, and each party's one term segment (issue #1443).
        Assert.Equal(6, table.Rows.Count);

        var site = table.Rows[1];
        Assert.Equal(GetSiteCommissionExportRows.SiteTotalLine, Cell(site, "Line"));
        Assert.Equal("7", Cell(site, "Transactions"));
        Assert.Equal("17.5", Cell(site, "GrossSales"));
        Assert.Equal("2.1", Cell(site, "CommissionDue"));

        var siteParty = table.Rows[2];
        Assert.Equal(GetSiteCommissionExportRows.PartyLine, Cell(siteParty, "Line"));
        Assert.Equal("Site", Cell(siteParty, "PaidTo"));
        Assert.Equal("PerTransaction", Cell(siteParty, "CommissionType"));
        Assert.Equal("0.2", Cell(siteParty, "AmountPerTransaction"));
        Assert.Equal("7", Cell(siteParty, "ChargedTransactions"));
        Assert.Equal("1.4", Cell(siteParty, "CommissionDue"));
        Assert.Equal(string.Empty, Cell(siteParty, "Transactions"));
        Assert.Equal(string.Empty, Cell(siteParty, "GrossSales"));

        var siteSegment = table.Rows[3];
        Assert.Equal(GetSiteCommissionExportRows.SegmentLine, Cell(siteSegment, "Line"));
        Assert.Equal("Site", Cell(siteSegment, "PaidTo"));
        Assert.Equal("1.4", Cell(siteSegment, "CommissionDue"));

        var jnvParty = table.Rows[4];
        Assert.Equal(GetSiteCommissionExportRows.PartyLine, Cell(jnvParty, "Line"));
        Assert.Equal(Jnv, Cell(jnvParty, "PaidTo"));
        Assert.Equal("0.7", Cell(jnvParty, "CommissionDue"));
        Assert.Equal("0.1", Cell(jnvParty, "AmountPerTransaction"));

        var jnvSegment = table.Rows[5];
        Assert.Equal(GetSiteCommissionExportRows.SegmentLine, Cell(jnvSegment, "Line"));
        Assert.Equal(Jnv, Cell(jnvSegment, "PaidTo"));
        Assert.Equal("0.1", Cell(jnvSegment, "AmountPerTransaction"));
        Assert.Equal("0.7", Cell(jnvSegment, "CommissionDue"));
        Assert.Equal(string.Empty, Cell(jnvSegment, "Transactions"));
        Assert.Equal(string.Empty, Cell(jnvSegment, "GrossSales"));
    }

    /// <summary>
    /// The owner's second reproduction of 21 December 2026: the site's own $0.20 agreement starts next
    /// month, so only JNV Vending's $0.10 applies this month. The site total may never show JNV at
    /// $0.20 - a name from one agreement beside a rate from another describes a party that is paid
    /// neither - so the name and the terms are taken from the one party that was paid.
    /// </summary>
    [Fact]
    public async Task The_export_never_states_a_partys_name_beside_another_agreements_terms()
    {
        await using var connection = await CreateSqliteAsync();
        await using (var seed = Context(connection))
        {
            seed.SiteCommissionAgreements.AddRange(
                PerTransaction(0.20m, null, from: new DateTime(2026, 11, 1)),
                PerTransaction(0.10m, Jnv));
            seed.NayaxSales.AddRange(Sales(1, 10, MondayMorningUtc, 2m));
            await seed.SaveChangesAsync();
        }

        await using var db = Context(connection);
        var table = await new GetSiteCommissionExportRows(SiteCommissions(db))
            .Handle(Monday, Monday, null, CancellationToken.None);

        var header = table.Rows[0].ToList();
        string Cell(IReadOnlyList<string> row, string column) => row[header.IndexOf(column)];

        var site = table.Rows[1];
        Assert.Equal(GetSiteCommissionExportRows.SiteTotalLine, Cell(site, "Line"));
        Assert.Equal(Jnv, Cell(site, "PaidTo"));
        Assert.Equal("0.1", Cell(site, "AmountPerTransaction"));
        Assert.Equal("PerTransaction", Cell(site, "CommissionType"));
        Assert.Equal("1.0", Cell(site, "CommissionDue"));
        // The site's own agreement exists and covers no sale in the period, which is the site party's
        // unchanged gap rule - and the diagnostics name it even though it charged nothing at all.
        Assert.Contains("Incomplete commission coverage affects Site.", Cell(site, "DataQuality"));

        var party = table.Rows[2];
        Assert.Equal(GetSiteCommissionExportRows.PartyLine, Cell(party, "Line"));
        Assert.Equal(Jnv, Cell(party, "PaidTo"));
        Assert.Equal("0.1", Cell(party, "AmountPerTransaction"));
        Assert.Equal("1.0", Cell(party, "CommissionDue"));
        Assert.Equal(string.Empty, Cell(party, "DataQuality"));
    }

    /// <summary>
    /// A site paid only its own single agreement exports exactly what it always did: the site total
    /// names "Site" and states that agreement's own type, rate and basis, because for one party the
    /// name and the terms already come from the same agreement.
    /// </summary>
    [Fact]
    public async Task The_export_of_a_site_paid_one_agreement_states_that_agreements_terms()
    {
        await using var connection = await CreateSqliteAsync();
        await using (var seed = Context(connection))
        {
            seed.SiteCommissionAgreements.Add(Percentage(0.10m, null));
            seed.NayaxSales.AddRange(Sales(1, 10, MondayMorningUtc, 2m));
            await seed.SaveChangesAsync();
        }

        await using var db = Context(connection);
        var table = await new GetSiteCommissionExportRows(SiteCommissions(db))
            .Handle(Monday, Monday, null, CancellationToken.None);

        var header = table.Rows[0].ToList();
        string Cell(IReadOnlyList<string> row, string column) => row[header.IndexOf(column)];

        var site = table.Rows[1];
        Assert.Equal("Site", Cell(site, "PaidTo"));
        Assert.Equal("Percentage", Cell(site, "CommissionType"));
        Assert.Equal("0.1", Cell(site, "CommissionRate"));
        Assert.Equal("GrossSales", Cell(site, "CommissionBasis"));
        Assert.Equal(string.Empty, Cell(site, "AmountPerTransaction"));
        Assert.Equal(string.Empty, Cell(site, "DataQuality"));
    }

    /// <summary>
    /// Issue #1443, over the real <c>Australia/Sydney</c> calendar: JNV Vending is paid $0.10 per
    /// transaction up to and including Monday and $0.20 from Tuesday, while the site's own $0.20 runs
    /// throughout. One sale each Sydney morning - 00:30, which in Sydney falls on the previous UTC
    /// date - is charged by the terms of its own business date, and JNV's row carries one segment per
    /// amount with the dates each covered. The segments sum to the party, and the parties to the site.
    /// </summary>
    [Fact]
    public async Task A_partys_amount_change_mid_period_is_reported_as_one_segment_per_amount()
    {
        await using var connection = await CreateSqliteAsync();
        await using (var seed = Context(connection))
        {
            seed.SiteCommissionAgreements.AddRange(
                PerTransaction(0.20m, null),
                PerTransaction(0.10m, Jnv, to: Monday),
                PerTransaction(0.20m, Jnv, from: Tuesday));
            seed.NayaxSales.AddRange(
                Sale(1, MondayMorningUtc, 2m),
                Sale(2, TuesdayMorningUtc, 2m),
                Sale(3, WednesdayMorningUtc, 2m));
            await seed.SaveChangesAsync();
        }

        await using var db = Context(connection);
        var row = Assert.Single(
            (await SiteCommissions(db).Handle(Monday, Wednesday, null, CancellationToken.None)).Rows);

        // $0.60 to the site plus $0.10 + $0.40 to JNV, with nothing unresolved for either party.
        Assert.Equal(1.10m, row.CommissionDue);
        Assert.False(row.HasConfigurationGap);
        Assert.False(row.HasOverlap);
        Assert.Equal(row.CommissionDue, row.Parties.Sum(party => party.CommissionDue));

        var jnv = Party(row, Jnv);
        Assert.Equal(0.50m, jnv.CommissionDue);
        // The party itself still reports no single amount - two of them charged it - and the segments
        // are where each amount is read.
        Assert.Null(jnv.CommissionType);
        Assert.Null(jnv.AmountPerTransaction);
        Assert.Equal(jnv.CommissionDue, jnv.Segments.Sum(segment => segment.CommissionDue));
        Assert.Equal(jnv.ChargedTransactionCount, jnv.Segments.Sum(segment => segment.ChargedTransactionCount));

        Assert.Equal(2, jnv.Segments.Count);
        Assert.Equal(0.10m, jnv.Segments[0].AmountPerTransaction);
        Assert.Equal([(Monday, Monday)], RangesOf(jnv.Segments[0]));
        Assert.Equal(1, jnv.Segments[0].ChargedTransactionCount);
        Assert.Equal(0.10m, jnv.Segments[0].CommissionDue);
        Assert.Equal(0.20m, jnv.Segments[1].AmountPerTransaction);
        Assert.Equal([(Tuesday, Wednesday)], RangesOf(jnv.Segments[1]));
        Assert.Equal(2, jnv.Segments[1].ChargedTransactionCount);
        Assert.Equal(0.40m, jnv.Segments[1].CommissionDue);

        // The site's own unchanged agreement is exactly one segment covering the whole period.
        var site = Party(row, "Site");
        var only = Assert.Single(site.Segments);
        Assert.Equal(0.20m, only.AmountPerTransaction);
        Assert.Equal([(Monday, Wednesday)], RangesOf(only));
        Assert.Equal(site.CommissionDue, only.CommissionDue);

        // The file carries the same split: one segment line per party and set of terms, each line
        // carrying the dates its own terms covered.
        var table = await new GetSiteCommissionExportRows(SiteCommissions(db))
            .Handle(Monday, Wednesday, null, CancellationToken.None);
        var header = table.Rows[0].ToList();
        string Cell(IReadOnlyList<string> exported, string column) => exported[header.IndexOf(column)];

        var segments = table.Rows
            .Where(exported => Cell(exported, "Line") == GetSiteCommissionExportRows.SegmentLine)
            .ToList();
        Assert.Equal(3, segments.Count);
        var jnvSegments = segments.Where(exported => Cell(exported, "PaidTo") == Jnv).ToList();
        Assert.Equal(["0.1", "0.2"], jnvSegments.Select(exported => Cell(exported, "AmountPerTransaction")));
        Assert.Equal(["0.1", "0.4"], jnvSegments.Select(exported => Cell(exported, "CommissionDue")));
        // Each of these sets of terms covered one unbroken stretch, so Coverage states it and the
        // period columns repeat it.
        Assert.Equal("2026-10-05..2026-10-05", Cell(jnvSegments[0], "Coverage"));
        Assert.Equal("2026-10-05", Cell(jnvSegments[0], "PeriodStart"));
        Assert.Equal("2026-10-05", Cell(jnvSegments[0], "PeriodEnd"));
        Assert.Equal("2026-10-06..2026-10-07", Cell(jnvSegments[1], "Coverage"));
        Assert.Equal("2026-10-06", Cell(jnvSegments[1], "PeriodStart"));
        Assert.Equal("2026-10-07", Cell(jnvSegments[1], "PeriodEnd"));
    }

    /// <summary>
    /// Issue #1443, as repaired: JNV Vending is paid $0.10 on Monday, $0.20 on Tuesday and Wednesday
    /// and $0.10 again from Thursday, with one sale each Sydney morning. The returning amount is one
    /// segment - one set of terms - carrying <strong>both</strong> of the stretches it charged, so
    /// neither the response nor the file ever says the $0.20 days were charged $0.10; the file states
    /// them in its <c>Coverage</c> column and leaves the two period columns blank, because a pair of
    /// dates cannot name two stretches without claiming the days between them.
    /// </summary>
    [Fact]
    public async Task A_party_that_returns_to_an_earlier_amount_carries_both_of_its_intervals()
    {
        await using var connection = await CreateSqliteAsync();
        await using (var seed = Context(connection))
        {
            seed.SiteCommissionAgreements.AddRange(
                PerTransaction(0.10m, Jnv, to: Monday),
                PerTransaction(0.20m, Jnv, from: Tuesday, to: Wednesday),
                PerTransaction(0.10m, Jnv, from: Thursday));
            seed.NayaxSales.AddRange(
                Sale(1, MondayMorningUtc, 2m),
                Sale(2, TuesdayMorningUtc, 2m),
                Sale(3, WednesdayMorningUtc, 2m),
                Sale(4, ThursdayMorningUtc, 2m),
                Sale(5, FridayMorningUtc, 2m));
            await seed.SaveChangesAsync();
        }

        await using var db = Context(connection);
        var row = Assert.Single(
            (await SiteCommissions(db).Handle(Monday, Friday, null, CancellationToken.None)).Rows);

        // $0.10 on three days and $0.20 on two, with nothing unresolved: coverage never broke.
        Assert.Equal(0.70m, row.CommissionDue);
        Assert.False(row.HasConfigurationGap);
        Assert.False(row.HasOverlap);

        var jnv = Party(row, Jnv);
        Assert.False(jnv.HasConfigurationGap);
        Assert.Equal(0.70m, jnv.CommissionDue);
        Assert.Equal(jnv.CommissionDue, jnv.Segments.Sum(segment => segment.CommissionDue));
        Assert.Equal(2, jnv.Segments.Count);

        var cheaper = jnv.Segments[0];
        Assert.Equal(0.10m, cheaper.AmountPerTransaction);
        Assert.Equal([(Monday, Monday), (Thursday, Friday)], RangesOf(cheaper));
        Assert.Equal(3, cheaper.ChargedTransactionCount);
        Assert.Equal(0.30m, cheaper.CommissionDue);
        Assert.DoesNotContain(cheaper.Ranges, range => range.From <= Tuesday && Tuesday <= range.To);

        var dearer = jnv.Segments[1];
        Assert.Equal(0.20m, dearer.AmountPerTransaction);
        Assert.Equal([(Tuesday, Wednesday)], RangesOf(dearer));
        Assert.Equal(0.40m, dearer.CommissionDue);

        var table = await new GetSiteCommissionExportRows(SiteCommissions(db))
            .Handle(Monday, Friday, null, CancellationToken.None);
        var header = table.Rows[0].ToList();
        string Cell(IReadOnlyList<string> exported, string column) => exported[header.IndexOf(column)];

        var segments = table.Rows
            .Where(exported => Cell(exported, "Line") == GetSiteCommissionExportRows.SegmentLine)
            .ToList();
        Assert.Equal(2, segments.Count);
        // Both stretches of the returning amount, and no claim on the two days between them.
        Assert.Equal("2026-10-05..2026-10-05; 2026-10-08..2026-10-09", Cell(segments[0], "Coverage"));
        Assert.Equal(string.Empty, Cell(segments[0], "PeriodStart"));
        Assert.Equal(string.Empty, Cell(segments[0], "PeriodEnd"));
        Assert.Equal("0.1", Cell(segments[0], "AmountPerTransaction"));
        Assert.Equal("0.3", Cell(segments[0], "CommissionDue"));
        Assert.Equal("2026-10-06..2026-10-07", Cell(segments[1], "Coverage"));
        Assert.Equal("2026-10-06", Cell(segments[1], "PeriodStart"));
        Assert.Equal("2026-10-07", Cell(segments[1], "PeriodEnd"));
        Assert.Equal("0.4", Cell(segments[1], "CommissionDue"));
        // The party line still carries the whole period and the sum of its segments.
        var party = Assert.Single(
            table.Rows.Where(exported => Cell(exported, "Line") == GetSiteCommissionExportRows.PartyLine));
        Assert.Equal("2026-10-05", Cell(party, "PeriodStart"));
        Assert.Equal("2026-10-09", Cell(party, "PeriodEnd"));
        Assert.Equal(string.Empty, Cell(party, "Coverage"));
        Assert.Equal("0.7", Cell(party, "CommissionDue"));
    }

    /// <summary>
    /// Issue #1443, as repaired: $0.10 ended on Tuesday and the same $0.10 restarted on Wednesday
    /// charged one unbroken stretch, so the party has one segment over one range - and, being charged
    /// on one set of terms, still reports its own amount exactly as a party paid one agreement does.
    /// Only contiguous identical terms merge.
    /// </summary>
    [Fact]
    public async Task Adjacent_agreements_with_identical_terms_are_one_segment_over_one_interval()
    {
        await using var connection = await CreateSqliteAsync();
        await using (var seed = Context(connection))
        {
            seed.SiteCommissionAgreements.AddRange(
                PerTransaction(0.10m, Jnv, to: Tuesday),
                PerTransaction(0.10m, Jnv, from: Wednesday));
            seed.NayaxSales.AddRange(
                Sale(1, MondayMorningUtc, 2m),
                Sale(2, TuesdayMorningUtc, 2m),
                Sale(3, WednesdayMorningUtc, 2m));
            await seed.SaveChangesAsync();
        }

        await using var db = Context(connection);
        var row = Assert.Single(
            (await SiteCommissions(db).Handle(Monday, Wednesday, null, CancellationToken.None)).Rows);

        var jnv = Party(row, Jnv);
        Assert.False(jnv.HasConfigurationGap);
        Assert.Equal(CommissionType.PerTransaction, jnv.CommissionType);
        Assert.Equal(0.10m, jnv.AmountPerTransaction);
        Assert.Equal(0.30m, jnv.CommissionDue);

        var segment = Assert.Single(jnv.Segments);
        Assert.Equal([(Monday, Wednesday)], RangesOf(segment));
        Assert.Equal(3, segment.ChargedTransactionCount);

        var table = await new GetSiteCommissionExportRows(SiteCommissions(db))
            .Handle(Monday, Wednesday, null, CancellationToken.None);
        var header = table.Rows[0].ToList();
        string Cell(IReadOnlyList<string> exported, string column) => exported[header.IndexOf(column)];

        var exported = Assert.Single(
            table.Rows.Where(line => Cell(line, "Line") == GetSiteCommissionExportRows.SegmentLine));
        Assert.Equal("2026-10-05..2026-10-07", Cell(exported, "Coverage"));
        Assert.Equal("2026-10-05", Cell(exported, "PeriodStart"));
        Assert.Equal("2026-10-07", Cell(exported, "PeriodEnd"));
    }

    /// <summary>
    /// Issue #1443, as repaired: the same $0.10 either side of a Tuesday no agreement of the party
    /// covers. The one segment those terms make carries the two stretches they charged and claims
    /// nothing in between, and the party's own gap warning - in the response and in the file - is what
    /// says its coverage was not continuous.
    /// </summary>
    [Fact]
    public async Task A_break_in_a_partys_coverage_keeps_the_two_intervals_of_one_set_of_terms_apart()
    {
        await using var connection = await CreateSqliteAsync();
        await using (var seed = Context(connection))
        {
            seed.SiteCommissionAgreements.AddRange(
                PerTransaction(0.10m, Jnv, to: Monday),
                PerTransaction(0.10m, Jnv, from: Wednesday));
            seed.NayaxSales.AddRange(
                Sale(1, MondayMorningUtc, 2m),
                Sale(2, TuesdayMorningUtc, 2m),
                Sale(3, WednesdayMorningUtc, 2m));
            await seed.SaveChangesAsync();
        }

        await using var db = Context(connection);
        var row = Assert.Single(
            (await SiteCommissions(db).Handle(Monday, Wednesday, null, CancellationToken.None)).Rows);

        // Tuesday's sale is charged nothing, and the party - not one of its amounts - says so.
        var jnv = Party(row, Jnv);
        Assert.True(jnv.HasConfigurationGap);
        Assert.Equal(SiteCommissionPartyReportRow.ConfigurationGapWarning, jnv.DataQuality);
        Assert.Equal(0.20m, jnv.CommissionDue);

        var segment = Assert.Single(jnv.Segments);
        Assert.Equal([(Monday, Monday), (Wednesday, Wednesday)], RangesOf(segment));
        Assert.Equal(2, segment.ChargedTransactionCount);
        Assert.Equal(0.20m, segment.CommissionDue);

        var table = await new GetSiteCommissionExportRows(SiteCommissions(db))
            .Handle(Monday, Wednesday, null, CancellationToken.None);
        var header = table.Rows[0].ToList();
        string Cell(IReadOnlyList<string> exported, string column) => exported[header.IndexOf(column)];

        var exported = Assert.Single(
            table.Rows.Where(line => Cell(line, "Line") == GetSiteCommissionExportRows.SegmentLine));
        Assert.Equal("2026-10-05..2026-10-05; 2026-10-07..2026-10-07", Cell(exported, "Coverage"));
        Assert.Equal(string.Empty, Cell(exported, "PeriodStart"));
        Assert.Equal(string.Empty, Cell(exported, "PeriodEnd"));
        var party = Assert.Single(
            table.Rows.Where(line => Cell(line, "Line") == GetSiteCommissionExportRows.PartyLine));
        Assert.Equal(SiteCommissionPartyReportRow.ConfigurationGapWarning, Cell(party, "DataQuality"));
    }

    /// <summary>
    /// Issue #1443: one party that moved from 10% of gross sales to $0.20 per transaction reports one
    /// segment of each kind - a rate and a basis on the first, an amount on the second - and the two
    /// sum to the party and to the site.
    /// </summary>
    [Fact]
    public async Task A_party_that_moved_from_a_percentage_to_an_amount_reports_a_segment_of_each_kind()
    {
        await using var connection = await CreateSqliteAsync();
        await using (var seed = Context(connection))
        {
            seed.SiteCommissionAgreements.AddRange(
                Percentage(0.10m, null, to: Monday),
                PerTransaction(0.20m, null, from: Tuesday));
            seed.NayaxSales.AddRange(
                Sale(1, MondayMorningUtc, 2m),
                Sale(2, TuesdayMorningUtc, 2m),
                Sale(3, WednesdayMorningUtc, 2m));
            await seed.SaveChangesAsync();
        }

        await using var db = Context(connection);
        var row = Assert.Single(
            (await SiteCommissions(db).Handle(Monday, Wednesday, null, CancellationToken.None)).Rows);

        // 10% of Monday's $2.00 plus $0.20 on each of the two later sales.
        Assert.Equal(0.60m, row.CommissionDue);
        Assert.False(row.HasConfigurationGap);

        var site = Party(row, "Site");
        Assert.Equal(0.60m, site.CommissionDue);
        Assert.Equal(site.CommissionDue, site.Segments.Sum(segment => segment.CommissionDue));
        Assert.Equal(site.EligibleSales, site.Segments.Sum(segment => segment.EligibleSales));

        var percentage = site.Segments[0];
        Assert.Equal(CommissionType.Percentage, percentage.CommissionType);
        Assert.Equal(0.10m, percentage.CommissionRate);
        Assert.Equal(CommissionBasis.GrossSales, percentage.Basis);
        Assert.Null(percentage.AmountPerTransaction);
        Assert.Equal(0, percentage.ChargedTransactionCount);
        Assert.Equal(2m, percentage.EligibleSales);
        Assert.Equal(0.20m, percentage.CommissionDue);
        Assert.Equal([(Monday, Monday)], RangesOf(percentage));

        var perTransaction = site.Segments[1];
        Assert.Equal(CommissionType.PerTransaction, perTransaction.CommissionType);
        Assert.Equal(0.20m, perTransaction.AmountPerTransaction);
        Assert.Null(perTransaction.CommissionRate);
        Assert.Equal(2, perTransaction.ChargedTransactionCount);
        Assert.Equal(0.40m, perTransaction.CommissionDue);
        Assert.Equal([(Tuesday, Wednesday)], RangesOf(perTransaction));
    }

    /// <summary>
    /// The regression guard for issue #1443: a site paid one unchanged percentage agreement has one
    /// party with exactly one segment carrying that party's own figures, and every field the row
    /// always had is untouched.
    /// </summary>
    [Fact]
    public async Task A_site_paid_one_unchanged_agreement_has_exactly_one_segment()
    {
        await using var connection = await CreateSqliteAsync();
        await using (var seed = Context(connection))
        {
            seed.SiteCommissionAgreements.Add(Percentage(0.10m, null));
            seed.NayaxSales.AddRange(Sales(1, 10, MondayMorningUtc, 2m));
            await seed.SaveChangesAsync();
        }

        await using var db = Context(connection);
        var row = Assert.Single((await SiteCommissions(db).Handle(Monday, Monday, null, CancellationToken.None)).Rows);

        Assert.Equal(2m, row.CommissionDue);
        Assert.Equal(0.10m, row.CommissionRate);
        Assert.Equal(CommissionBasis.GrossSales, row.Basis);
        Assert.False(row.UsesMultipleRates);
        Assert.Null(row.DataQuality);

        var site = Assert.Single(row.Parties);
        Assert.Equal(CommissionType.Percentage, site.CommissionType);
        Assert.Equal(0.10m, site.CommissionRate);

        var segment = Assert.Single(site.Segments);
        Assert.Equal(CommissionType.Percentage, segment.CommissionType);
        Assert.Equal(0.10m, segment.CommissionRate);
        Assert.Equal(CommissionBasis.GrossSales, segment.Basis);
        Assert.Null(segment.AmountPerTransaction);
        Assert.Equal(0, segment.ChargedTransactionCount);
        Assert.Equal(site.EligibleSales, segment.EligibleSales);
        Assert.Equal(site.CommissionDue, segment.CommissionDue);
        // The agreement started long before the period and has not ended, so its segment covers the
        // period itself, as one range.
        Assert.Equal([(Monday, Monday)], RangesOf(segment));
    }

    /// <summary>
    /// An unavailable report exports one marked line carrying the reason, never an empty file that
    /// reads as a site owing nothing (issue #731).
    /// </summary>
    [Fact]
    public async Task The_export_of_an_unavailable_report_states_the_reason()
    {
        await using var connection = await CreateSqliteAsync();
        await using var db = Context(connection);
        var nayax = new Mock<INayaxLynxClient>();
        nayax.Setup(x => x.GetMachinesAsync(It.IsAny<CancellationToken>()))
            .ThrowsAsync(new NayaxNotConnectedException(Inventory.Domain.Nayax.NayaxConnectionStatus.NotConfigured));
        var report = new GetSiteCommissionReport(
            nayax.Object, new EfSiteCommissionStore(db), new SiteNameResolver(), Sydney);

        var table = await new GetSiteCommissionExportRows(report)
            .Handle(Monday, Monday, null, CancellationToken.None);

        var header = table.Rows[0].ToList();
        var row = Assert.Single(table.Rows.Skip(1));
        Assert.Equal(GetSiteCommissionExportRows.UnavailableLine, row[header.IndexOf("Line")]);
        Assert.Contains("unavailable", row[header.IndexOf("DataQuality")], StringComparison.OrdinalIgnoreCase);
    }

    private static SiteCommissionPartyReportRow Party(SiteCommissionReportRow row, string paidTo) =>
        Assert.Single(row.Parties, party => party.PaidTo == paidTo);

    /// <summary>The dates one segment covered, as pairs, so an assertion reads as the intervals it is.</summary>
    private static (DateTime From, DateTime To)[] RangesOf(SiteCommissionTermSegmentReportRow segment) =>
        [.. segment.Ranges.Select(range => (range.From, range.To))];

    private static ReportingFilterDto Filter(DateTime businessDate) => new(From: businessDate, To: businessDate);

    private static SiteCommissionAgreement PerTransaction(
        decimal amount, string? paidTo, DateTime? from = null, DateTime? to = null) => new()
        {
            SiteId = SiteId,
            EffectiveFrom = from ?? new DateTime(2026, 1, 1),
            EffectiveTo = to,
            CommissionType = CommissionType.PerTransaction,
            AmountPerTransaction = amount,
            PaidTo = SiteCommissionParty.Normalize(paidTo),
            Frequency = CommissionFrequency.Monthly,
        };

    private static SiteCommissionAgreement Percentage(
        decimal rate, string? paidTo, DateTime? from = null, DateTime? to = null) => new()
        {
            SiteId = SiteId,
            EffectiveFrom = from ?? new DateTime(2026, 1, 1),
            EffectiveTo = to,
            CommissionRate = rate,
            Basis = CommissionBasis.GrossSales,
            PaidTo = SiteCommissionParty.Normalize(paidTo),
            Frequency = CommissionFrequency.Monthly,
        };

    private static IEnumerable<NayaxSales> Sales(
        long firstTransactionId, int count, DateTime instantUtc, decimal value, decimal? cost = null) =>
        Enumerable.Range(0, count).Select(offset => Sale(firstTransactionId + offset, instantUtc, value, cost));

    private static NayaxSales Sale(
        long transactionId, DateTime instantUtc, decimal value, decimal? cost = null,
        string paymentMethod = "Credit Card") => new()
        {
            TransactionID = transactionId,
            MachineID = MachineId,
            SettlementValue = value,
            PaymentMethod = paymentMethod,
            MachineAuthorizationTime = instantUtc,
            TransactionStatusId = NayaxTransactionStatusIds.Completed,
            CostOfGoodsSold = cost,
        };

    private static IGetSiteCommissionReport SiteCommissions(AppDbContext db) =>
        new GetSiteCommissionReport(
            Fleet(), new EfSiteCommissionStore(db), new SiteNameResolver(), Sydney);

    private static INayaxLynxClient Fleet()
    {
        var nayax = new Mock<INayaxLynxClient>();
        nayax.Setup(x => x.GetMachinesAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync([new NayaxMachine { MachineID = MachineId, CustomerID = SiteId }]);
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
        new(new EfTransactionSalesReportFactsProvider(db, Sydney, Fleet()));

    private static GetDashboardReport Dashboard(AppDbContext db, IGetSiteCommissionReport commissions) =>
        new(Bookkeeping(db, commissions), Products(db),
            new EfDashboardReportFactsProvider(db, commissions, Sydney));

    private static GetReconciliationReport Reconciliation(AppDbContext db) =>
        new(new EfReconciliationReportFactsProvider(db, Sydney));

    private static GetReportExportRows Exports(AppDbContext db)
    {
        var commissions = SiteCommissions(db);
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
