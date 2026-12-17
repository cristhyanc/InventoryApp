using Inventory.Application.Commissions;
using Inventory.Application.Nayax;
using Inventory.Application.NayaxProcessingFees;
using Inventory.Application.Reporting.Transactions;
using Inventory.Application.Reporting.Shared;
using Inventory.Domain.FinancialConfiguration;
using Inventory.Domain.Machines;
using Inventory.Infrastructure.Persistence;
using Inventory.Infrastructure.Data;
using Inventory.Infrastructure.Models;
using Inventory.Infrastructure.Reporting.Persistence;
using Inventory.Infrastructure.Sites;
using Moq;
using InventoryApi.Tests.Application.Time;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace InventoryApi.Tests.Adapters.Persistence;

/// <summary>
/// Relational SQLite tests for the machine dashboard facts adapter's financial periods (issue #310).
/// A dashboard period starts and ends at an <c>Australia/Sydney</c> business-day boundary, which falls
/// in the middle of a UTC day, so the period a sale's revenue is counted in and the period its Nayax
/// processing fee is charged to must be the same period. These tests pin an instant where the Sydney
/// business date and the UTC date differ, which is where the two used to disagree: the fee lookup is a
/// date-range contract, and truncating Sydney-derived boundaries to whole UTC dates widened the fee
/// window to every UTC day the period touched.
/// </summary>
public class EfMachineDashboardFactsStoreTests
{
    /// <summary>
    /// 14:30 UTC on Wednesday 11 March 2026 is 01:30 on Thursday 12 March in Sydney (AEDT, +11), so
    /// the dashboard's "today" runs from 11 March 13:00 UTC to that instant, entirely inside UTC
    /// 11 March.
    /// </summary>
    private static readonly FixedSydneyTime Time =
        new(new DateTime(2026, 3, 11, 14, 30, 0, DateTimeKind.Utc));

    private const long MachineId = 10;
    private const long SiteId = 91;

    /// <summary>20:00 on Wednesday 11 March in Sydney: the business day before the dashboard's.</summary>
    private static readonly DateTime YesterdayInSydney =
        new(2026, 3, 11, 9, 0, 0, DateTimeKind.Utc);

    /// <summary>01:00 on Thursday 12 March in Sydney: inside the dashboard's own business day.</summary>
    private static readonly DateTime TodayInSydney =
        new(2026, 3, 11, 14, 0, 0, DateTimeKind.Utc);

    [Fact]
    public async Task Today_estimates_fees_only_for_the_sales_its_revenue_counts()
    {
        await using var connection = await CreateSqliteAsync();
        await using var db = Db(connection);
        db.NayaxProcessingFeeRates.Add(new NayaxProcessingFeeRate
        {
            EffectiveFrom = new DateTime(2020, 1, 1),
            FeeExGst = .20m
        });
        db.NayaxSales.AddRange(
            CardSale(1, YesterdayInSydney, settlementValue: 5m, costOfGoodsSold: 2m),
            CardSale(2, TodayInSydney, settlementValue: 6m, costOfGoodsSold: 3m));
        await db.SaveChangesAsync();

        var facts = await Store(db).GetFactsAsync(MachineId, SiteId, Time.Window, CancellationToken.None);

        // Only the sale inside the Sydney business day counts towards revenue, and only that sale is
        // charged a fee: one estimated transaction at 0.20 excluding GST is 0.22 including GST. The
        // previous evening's sale is in neither total.
        Assert.Equal(6m, facts.Today.GrossRevenue);
        Assert.Equal(.22m, facts.Today.ProfitInputs.FeesIncludingGst);
        Assert.Equal(3m, facts.Today.ProfitInputs.NetSalesBeforeFees);
        Assert.False(facts.Today.ProfitInputs.ResolutionUnavailable);
        Assert.False(facts.Today.ProfitInputs.HasMissingFeeRates);
    }

    [Fact]
    public async Task Today_charges_the_imported_fee_of_its_own_business_day_and_does_not_estimate_it_again()
    {
        await using var connection = await CreateSqliteAsync();
        await using var db = Db(connection);
        db.NayaxProcessingFeeRates.Add(new NayaxProcessingFeeRate
        {
            EffectiveFrom = new DateTime(2020, 1, 1),
            FeeExGst = .20m
        });
        db.NayaxSales.Add(CardSale(1, TodayInSydney, settlementValue: 6m, costOfGoodsSold: 3m));

        // Imported fee data is authoritative for the dates it covers, and it covers Thursday
        // 12 March - the Sydney business day the dashboard means, not the UTC day its instants fall on.
        var file = new ImportedFile { FileName = "fees.xml", FileHash = "fees", ImportedAt = Time.NowUtc };
        file.Reimbursements.Add(new ImportedReimbursement
        {
            ReimbursementStartDate = new DateTime(2026, 3, 12),
            ReimbursementEndDate = new DateTime(2026, 3, 12),
            Devices = { new ImportedReimbursementDevice { MachineNumber = "10", ProcessingFee = 2m } }
        });
        db.ImportedFiles.Add(file);
        await db.SaveChangesAsync();

        var facts = await Store(db).GetFactsAsync(MachineId, SiteId, Time.Window, CancellationToken.None);

        // 2.00 actual excluding GST plus 0.20 GST, and no estimate on top of the covered day.
        Assert.Equal(2.20m, facts.Today.ProfitInputs.FeesIncludingGst);
        Assert.Equal(3m, facts.Today.ProfitInputs.NetSalesBeforeFees);
        Assert.False(facts.Today.ProfitInputs.HasMissingFeeRates);
    }

    /// <summary>
    /// The previous comparable day (issue #1177), over the relational database and the real Sydney
    /// calendar. 01:30 on Thursday 12 March in Sydney is ninety minutes into today, so the baseline
    /// is Wednesday 11 March from its own midnight (10 March 13:00 UTC) to 01:30 (10 March 14:30
    /// UTC). Each seeded transaction sits on one side of a boundary the figure would get wrong if it
    /// were derived from the UTC date, from a fixed offset or from a different counting policy.
    /// </summary>
    [Fact]
    public async Task PreviousComparableDay_counts_the_sales_before_the_same_time_yesterday_and_no_others()
    {
        await using var connection = await CreateSqliteAsync();
        await using var db = Db(connection);
        db.NayaxSales.AddRange(
            // 00:00 on Wednesday 11 March in Sydney: exactly the baseline's first instant, on the
            // UTC day before it.
            CardSale(1, new DateTime(2026, 3, 10, 13, 0, 0, DateTimeKind.Utc), settlementValue: 7m, costOfGoodsSold: 1m),
            // 01:00 on Wednesday 11 March in Sydney: before the cutoff, and its UTC date (10 March)
            // is not its business date (11 March).
            CardSale(2, new DateTime(2026, 3, 10, 14, 0, 0, DateTimeKind.Utc), settlementValue: 11m, costOfGoodsSold: 1m),
            // 23:59:59.999 on Tuesday 10 March in Sydney: one millisecond before the baseline began.
            CardSale(3, new DateTime(2026, 3, 10, 12, 59, 59, 999, DateTimeKind.Utc), settlementValue: 1000m, costOfGoodsSold: 1m),
            // 20:00 on Wednesday 11 March in Sydney: yesterday, but long after the cutoff. This is
            // the sale a comparison against yesterday's *whole* day would wrongly include.
            CardSale(4, YesterdayInSydney, settlementValue: 2000m, costOfGoodsSold: 1m),
            // 01:00 on Thursday 12 March in Sydney: today, which the baseline it is compared with
            // must never reach into.
            CardSale(5, TodayInSydney, settlementValue: 13m, costOfGoodsSold: 1m),
            // Refunded, before the cutoff: counted by neither figure, because the baseline uses the
            // same completed-sale policy today's revenue uses.
            RefundedCardSale(6, new DateTime(2026, 3, 10, 13, 30, 0, DateTimeKind.Utc), settlementValue: 3000m));
        await db.SaveChangesAsync();

        var facts = await Store(db).GetFactsAsync(MachineId, SiteId, Time.Window, CancellationToken.None);

        Assert.Equal(18m, facts.PreviousComparableDayGrossRevenue);
        Assert.Equal(13m, facts.Today.GrossRevenue);
    }

    /// <summary>
    /// A baseline with no completed sale is an honest <c>0</c>: the machine traded today and not at
    /// the same point yesterday, which is a real comparison and not a missing figure.
    /// </summary>
    [Fact]
    public async Task PreviousComparableDay_is_zero_when_no_completed_sale_falls_in_it()
    {
        await using var connection = await CreateSqliteAsync();
        await using var db = Db(connection);
        db.NayaxSales.Add(CardSale(1, TodayInSydney, settlementValue: 6m, costOfGoodsSold: 3m));
        await db.SaveChangesAsync();

        var facts = await Store(db).GetFactsAsync(MachineId, SiteId, Time.Window, CancellationToken.None);

        Assert.Equal(0m, facts.PreviousComparableDayGrossRevenue);
        Assert.Equal(6m, facts.Today.GrossRevenue);
    }

    /// <summary>
    /// The baseline is revenue only (issue #1177): it carries no profit, so no processing fee is
    /// looked up for it. The fee engine is still asked for exactly the six periods whose direct
    /// profit subtracts one, and never for the previous comparable day.
    /// </summary>
    [Fact]
    public async Task PreviousComparableDay_asks_the_fee_engine_for_nothing()
    {
        await using var connection = await CreateSqliteAsync();
        await using var db = Db(connection);
        db.NayaxSales.Add(CardSale(
            1, new DateTime(2026, 3, 10, 14, 0, 0, DateTimeKind.Utc), settlementValue: 11m, costOfGoodsSold: 1m));
        await db.SaveChangesAsync();
        var fees = new RecordingProcessingFees(TestFinancialUseCases.ProcessingFees(db, Time.Calendar));

        var facts = await new EfMachineDashboardFactsStore(db, fees, Time.Calendar)
            .GetFactsAsync(MachineId, SiteId, Time.Window, CancellationToken.None);

        Assert.Equal(11m, facts.PreviousComparableDayGrossRevenue);
        Assert.Equal(6, fees.Periods.Count);
        Assert.DoesNotContain(
            Time.Window.PreviousComparableDay.StartUtc, fees.Periods.Select(period => period.StartUtc));
        Assert.DoesNotContain(
            new DateTime(2026, 3, 11), fees.Periods.Select(period => period.FirstBusinessDate));
    }

    /// <summary>
    /// The whole previous day (issue #1215), over the relational database and the real Sydney
    /// calendar. It is Wednesday 11 March from its own midnight (10 March 13:00 UTC) to one
    /// millisecond before Thursday 12 March's (11 March 13:00 UTC), whatever the time is now - so,
    /// unlike the previous comparable day, it includes the 20:00 sale made long after the current
    /// time of day. Both midnight boundaries are pinned to the millisecond.
    /// </summary>
    [Fact]
    public async Task PreviousDay_counts_every_completed_sale_of_yesterday_and_no_others()
    {
        await using var connection = await CreateSqliteAsync();
        await using var db = Db(connection);
        db.NayaxSales.AddRange(
            // 00:00 on Wednesday 11 March in Sydney: yesterday's first instant.
            CardSale(1, new DateTime(2026, 3, 10, 13, 0, 0, DateTimeKind.Utc), settlementValue: 7m, costOfGoodsSold: 1m),
            // 23:59:59.999 on Tuesday 10 March in Sydney: one millisecond before yesterday began.
            CardSale(2, new DateTime(2026, 3, 10, 12, 59, 59, 999, DateTimeKind.Utc), settlementValue: 1000m, costOfGoodsSold: 1m),
            // 20:00 on Wednesday 11 March in Sydney: later yesterday than the current time today.
            CardSale(3, YesterdayInSydney, settlementValue: 20m, costOfGoodsSold: 1m),
            // 23:59:59.999 on Wednesday 11 March in Sydney: yesterday's last instant.
            CardSale(4, new DateTime(2026, 3, 11, 12, 59, 59, 999, DateTimeKind.Utc), settlementValue: 4m, costOfGoodsSold: 1m),
            // 00:00 on Thursday 12 March in Sydney: today's first instant, never yesterday's.
            CardSale(5, new DateTime(2026, 3, 11, 13, 0, 0, DateTimeKind.Utc), settlementValue: 300m, costOfGoodsSold: 1m),
            // Refunded yesterday: counted by neither figure, by the same completed-sale policy.
            RefundedCardSale(6, new DateTime(2026, 3, 11, 2, 0, 0, DateTimeKind.Utc), settlementValue: 3000m));
        await db.SaveChangesAsync();

        var facts = await Store(db).GetFactsAsync(MachineId, SiteId, Time.Window, CancellationToken.None);

        Assert.Equal(31m, facts.PreviousDayGrossRevenue);
        Assert.Equal(300m, facts.Today.GrossRevenue);

        // The same-time baseline keeps its meaning: only the first ninety minutes of yesterday.
        Assert.Equal(7m, facts.PreviousComparableDayGrossRevenue);
    }

    /// <summary>
    /// The final millisecond of yesterday is yesterday's (issue #1215 repair): a sale stored at
    /// 23:59:59.9995 on Wednesday 11 March in Sydney - after the last whole millisecond, before
    /// Thursday's midnight - round-trips through SQLite and is counted, and a sale exactly at
    /// Thursday's midnight is today's and not yesterday's.
    /// </summary>
    [Fact]
    public async Task PreviousDay_counts_a_sale_inside_its_final_millisecond_and_not_one_at_todays_midnight()
    {
        await using var connection = await CreateSqliteAsync();
        await using var db = Db(connection);
        var todaysMidnightUtc = new DateTime(2026, 3, 11, 13, 0, 0, DateTimeKind.Utc);
        db.NayaxSales.AddRange(
            CardSale(1, todaysMidnightUtc.AddTicks(-5_000), settlementValue: 9m, costOfGoodsSold: 1m),
            CardSale(2, todaysMidnightUtc, settlementValue: 300m, costOfGoodsSold: 1m));
        await db.SaveChangesAsync();

        var facts = await Store(db).GetFactsAsync(MachineId, SiteId, Time.Window, CancellationToken.None);

        Assert.Equal(9m, facts.PreviousDayGrossRevenue);
        Assert.Equal(300m, facts.Today.GrossRevenue);
    }

    /// <summary>
    /// A whole previous day with no completed sale is an honest <c>0</c>, not a missing figure.
    /// </summary>
    [Fact]
    public async Task PreviousDay_is_zero_when_no_completed_sale_falls_in_it()
    {
        await using var connection = await CreateSqliteAsync();
        await using var db = Db(connection);
        db.NayaxSales.Add(CardSale(1, TodayInSydney, settlementValue: 6m, costOfGoodsSold: 3m));
        await db.SaveChangesAsync();

        var facts = await Store(db).GetFactsAsync(MachineId, SiteId, Time.Window, CancellationToken.None);

        Assert.Equal(0m, facts.PreviousDayGrossRevenue);
        Assert.Equal(6m, facts.Today.GrossRevenue);
    }

    /// <summary>
    /// Revenue only (issue #1215): the fee engine is still asked for exactly the six periods whose
    /// direct profit subtracts a fee, and never for the whole previous day.
    /// </summary>
    [Fact]
    public async Task PreviousDay_asks_the_fee_engine_for_nothing()
    {
        await using var connection = await CreateSqliteAsync();
        await using var db = Db(connection);
        db.NayaxSales.Add(CardSale(1, YesterdayInSydney, settlementValue: 20m, costOfGoodsSold: 1m));
        await db.SaveChangesAsync();
        var fees = new RecordingProcessingFees(TestFinancialUseCases.ProcessingFees(db, Time.Calendar));

        var facts = await new EfMachineDashboardFactsStore(db, fees, Time.Calendar)
            .GetFactsAsync(MachineId, SiteId, Time.Window, CancellationToken.None);

        Assert.Equal(20m, facts.PreviousDayGrossRevenue);
        Assert.Equal(6, fees.Periods.Count);
        Assert.DoesNotContain(Time.Window.PreviousDay.EndUtc, fees.Periods.Select(period => period.EndUtc));
        Assert.DoesNotContain(
            new DateTime(2026, 3, 11), fees.Periods.Select(period => period.FirstBusinessDate));
    }

    /// <summary>
    /// The previous comparable month (issue #1180), over the relational database and the real Sydney
    /// calendar. 01:30 on Thursday 12 March in Sydney is ninety minutes into today, so the baseline is
    /// February from 1 February's own midnight (31 January 13:00 UTC) to 01:30 on 12 February
    /// (11 February 14:30 UTC). The first of those instants is more than a month before the read, so
    /// the sale on it also proves the sales read reaches back to the period's own start: the former
    /// one-month lower bound did not reach the start of the previous month at all.
    /// </summary>
    [Fact]
    public async Task PreviousComparableMonth_counts_the_sales_before_the_same_point_last_month_and_no_others()
    {
        await using var connection = await CreateSqliteAsync();
        await using var db = Db(connection);
        db.NayaxSales.AddRange(
            // 00:00 on Sunday 1 February in Sydney: exactly the baseline's first instant, and well
            // outside the one-month window the adapter used to read.
            CardSale(1, new DateTime(2026, 1, 31, 13, 0, 0, DateTimeKind.Utc), settlementValue: 7m, costOfGoodsSold: 1m),
            // 01:30 on Thursday 12 February in Sydney: exactly the cutoff, which is inclusive.
            CardSale(2, new DateTime(2026, 2, 11, 14, 30, 0, DateTimeKind.Utc), settlementValue: 11m, costOfGoodsSold: 1m),
            // One millisecond later: past the point this month has reached.
            CardSale(3, new DateTime(2026, 2, 11, 14, 30, 0, 1, DateTimeKind.Utc), settlementValue: 1000m, costOfGoodsSold: 1m),
            // 23:59:59.999 on Saturday 31 January in Sydney: one millisecond before February began.
            CardSale(4, new DateTime(2026, 1, 31, 12, 59, 59, 999, DateTimeKind.Utc), settlementValue: 2000m, costOfGoodsSold: 1m),
            // 20:00 on Thursday 12 February in Sydney: the comparable day, long after the cutoff.
            // This is the sale a comparison against the whole of last month would wrongly include.
            CardSale(5, new DateTime(2026, 2, 12, 9, 0, 0, DateTimeKind.Utc), settlementValue: 3000m, costOfGoodsSold: 1m),
            // Refunded, inside the baseline: counted by neither figure, because the baseline uses the
            // same completed-sale policy this month's revenue uses.
            RefundedCardSale(6, new DateTime(2026, 2, 5, 9, 0, 0, DateTimeKind.Utc), settlementValue: 4000m),
            // This month, which the baseline it is compared with must never reach into.
            CardSale(7, TodayInSydney, settlementValue: 13m, costOfGoodsSold: 1m));
        await db.SaveChangesAsync();

        var facts = await Store(db).GetFactsAsync(MachineId, SiteId, Time.Window, CancellationToken.None);

        Assert.Equal(18m, facts.PreviousComparableMonthGrossRevenue);
        Assert.Equal(13m, facts.MonthToDate.GrossRevenue);
    }

    /// <summary>
    /// A baseline with no completed sale is an honest <c>0</c>, exactly as the day baseline's is: the
    /// machine traded this month and not at the same point last month, which is a real comparison.
    /// </summary>
    [Fact]
    public async Task PreviousComparableMonth_is_zero_when_no_completed_sale_falls_in_it()
    {
        await using var connection = await CreateSqliteAsync();
        await using var db = Db(connection);
        db.NayaxSales.Add(CardSale(1, TodayInSydney, settlementValue: 6m, costOfGoodsSold: 3m));
        await db.SaveChangesAsync();

        var facts = await Store(db).GetFactsAsync(MachineId, SiteId, Time.Window, CancellationToken.None);

        Assert.Equal(0m, facts.PreviousComparableMonthGrossRevenue);
        Assert.Equal(6m, facts.MonthToDate.GrossRevenue);
    }

    /// <summary>
    /// The month baseline is revenue only (issue #1180), like the day baseline beside it: the fee
    /// engine is still asked for exactly the six periods whose direct profit subtracts a fee, and for
    /// neither baseline.
    /// </summary>
    [Fact]
    public async Task PreviousComparableMonth_asks_the_fee_engine_for_nothing()
    {
        await using var connection = await CreateSqliteAsync();
        await using var db = Db(connection);
        db.NayaxSales.Add(CardSale(
            1, new DateTime(2026, 2, 5, 9, 0, 0, DateTimeKind.Utc), settlementValue: 11m, costOfGoodsSold: 1m));
        await db.SaveChangesAsync();
        var fees = new RecordingProcessingFees(TestFinancialUseCases.ProcessingFees(db, Time.Calendar));

        var facts = await new EfMachineDashboardFactsStore(db, fees, Time.Calendar)
            .GetFactsAsync(MachineId, SiteId, Time.Window, CancellationToken.None);

        Assert.Equal(11m, facts.PreviousComparableMonthGrossRevenue);
        Assert.Equal(6, fees.Periods.Count);
        Assert.DoesNotContain(
            Time.Window.PreviousComparableMonth.StartUtc, fees.Periods.Select(period => period.StartUtc));
        Assert.DoesNotContain(
            new DateTime(2026, 2, 1), fees.Periods.Select(period => period.FirstBusinessDate));
    }

    /// <summary>
    /// The wider read feeds the new figure and nothing else (issue #1180). An older sale with no
    /// persisted COGS - between one and two months back, so inside the new period and outside the
    /// last month the commission and status facts are built from - must not change
    /// <c>profitabilityStatus</c>, and the costed sale inside this month keeps its own profit. Before
    /// the read widened such a sale was never loaded at all, so reading it must not be the same thing
    /// as counting it.
    /// </summary>
    [Fact]
    public async Task An_older_uncosted_sale_the_wider_read_loads_does_not_change_the_profitability_facts()
    {
        await using var connection = await CreateSqliteAsync();
        await using var db = Db(connection);
        db.NayaxProcessingFeeRates.Add(new NayaxProcessingFeeRate
        {
            EffectiveFrom = new DateTime(2020, 1, 1),
            FeeExGst = .20m
        });
        db.NayaxSales.AddRange(
            CardSale(1, TodayInSydney, settlementValue: 6m, costOfGoodsSold: 3m),
            UncostedCardSale(2, new DateTime(2026, 2, 5, 9, 0, 0, DateTimeKind.Utc), settlementValue: 50m));
        await db.SaveChangesAsync();

        var facts = await Store(db).GetFactsAsync(MachineId, SiteId, Time.Window, CancellationToken.None);

        Assert.False(facts.StatusInputs.AnyCompletedSaleMissingCogs);
        Assert.Equal(50m, facts.PreviousComparableMonthGrossRevenue);
        Assert.Equal(6m, facts.MonthToDate.GrossRevenue);
        Assert.Equal(3m, facts.MonthToDate.ProfitInputs.NetSalesBeforeFees);
        Assert.False(facts.MonthToDate.ProfitInputs.ResolutionUnavailable);
    }

    /// <summary>
    /// The commission agreements are selected from exactly the sales they were selected from before
    /// the read widened (issue #1180): their lower bound is the earliest sale of the <em>last
    /// month</em>, not of the whole read. The seeded agreement expired on 5 February, which is before
    /// the earliest sale of the last month and after the earliest sale the new period reads, so
    /// taking the lower bound from the wider read would admit an agreement that covers no sale of any
    /// published period - and the adapter reports a period whose agreement list is non-empty and
    /// whose sale no agreement covers as having no resolvable profit at all.
    /// </summary>
    [Fact]
    public async Task An_older_sale_the_wider_read_loads_does_not_widen_the_commission_agreement_window()
    {
        await using var connection = await CreateSqliteAsync();
        await using var db = Db(connection);
        db.NayaxProcessingFeeRates.Add(new NayaxProcessingFeeRate
        {
            EffectiveFrom = new DateTime(2020, 1, 1),
            FeeExGst = .20m
        });
        db.SiteCommissionAgreements.Add(new SiteCommissionAgreement
        {
            SiteId = SiteId,
            EffectiveFrom = new DateTime(2025, 1, 1),
            EffectiveTo = new DateTime(2026, 2, 5),
            CommissionRate = 0.10m,
            Basis = CommissionBasis.GrossSales,
        });
        db.NayaxSales.AddRange(
            CardSale(1, TodayInSydney, settlementValue: 6m, costOfGoodsSold: 3m),
            // 20:00 on Tuesday 3 February in Sydney: inside the new period, and before the expired
            // agreement's own end.
            CardSale(2, new DateTime(2026, 2, 3, 9, 0, 0, DateTimeKind.Utc), settlementValue: 50m, costOfGoodsSold: 10m));
        await db.SaveChangesAsync();

        var facts = await Store(db).GetFactsAsync(MachineId, SiteId, Time.Window, CancellationToken.None);

        Assert.False(facts.StatusInputs.SiteCommissionCoverageAmbiguousOrMissing);
        Assert.Null(MachineProfitabilityStatusPolicy.Determine(facts.StatusInputs));
        Assert.Equal(50m, facts.PreviousComparableMonthGrossRevenue);

        // Today's own profit still resolves, with no commission: 6.00 gross - 3.00 cost.
        Assert.False(facts.Today.ProfitInputs.ResolutionUnavailable);
        Assert.Equal(3m, facts.Today.ProfitInputs.NetSalesBeforeFees);
    }

    /// <summary>
    /// Issue #1420: the machine dashboard's profit subtracts a per-transaction agreement's amount once
    /// for every completed sale it counts, through the same calculator the Commission report uses.
    /// </summary>
    [Fact]
    public async Task Today_subtracts_a_per_transaction_commission_once_per_completed_sale()
    {
        await using var connection = await CreateSqliteAsync();
        await using var db = Db(connection);
        db.NayaxProcessingFeeRates.Add(new NayaxProcessingFeeRate
        {
            EffectiveFrom = new DateTime(2020, 1, 1),
            FeeExGst = .20m
        });
        db.SiteCommissionAgreements.Add(new SiteCommissionAgreement
        {
            SiteId = SiteId,
            EffectiveFrom = new DateTime(2025, 1, 1),
            CommissionType = CommissionType.PerTransaction,
            CommissionRate = null,
            Basis = null,
            AmountPerTransaction = 0.30m,
        });
        db.NayaxSales.AddRange(
            CardSale(1, TodayInSydney, settlementValue: 6m, costOfGoodsSold: 3m),
            CardSale(2, TodayInSydney, settlementValue: 4m, costOfGoodsSold: 1m),
            RefundedCardSale(3, TodayInSydney, settlementValue: 4m));
        await db.SaveChangesAsync();

        var facts = await Store(db).GetFactsAsync(MachineId, SiteId, Time.Window, CancellationToken.None);

        // 10.00 gross - 4.00 cost - two completed sales at 0.30; the refunded sale is not charged.
        Assert.False(facts.Today.ProfitInputs.ResolutionUnavailable);
        Assert.Equal(10m, facts.Today.GrossRevenue);
        Assert.Equal(5.40m, facts.Today.ProfitInputs.NetSalesBeforeFees);
    }

    public static TheoryData<string, CommissionType, decimal, CommissionType, decimal, decimal> MidnightAgreementChanges => new()
    {
        // The old agreement charged on the sale's UTC date (11 March) would be the wrong one in
        // every case: the 01:00 sale belongs to Sydney's 12 March.
        { "percentage to per-transaction", CommissionType.Percentage, 0.10m, CommissionType.PerTransaction, 0.30m, 0.30m },
        { "per-transaction amount change", CommissionType.PerTransaction, 0.20m, CommissionType.PerTransaction, 0.30m, 0.30m },
        { "percentage rate change", CommissionType.Percentage, 0.10m, CommissionType.Percentage, 0.20m, 1.20m },
        { "per-transaction to percentage", CommissionType.PerTransaction, 0.30m, CommissionType.Percentage, 0.10m, 0.60m },
    };

    /// <summary>
    /// Issue #1420 (and #1252): an agreement that changes at Sydney midnight is resolved by each
    /// sale's business date on the machine dashboard too. The sale at 01:00 on Thursday 12 March in
    /// Sydney is 14:00Z on Wednesday 11 March, so resolving from the stored instant's date charged it
    /// under the agreement that ended on 11 March while the Commission and Transactions reports
    /// charged the new one. All three are asked here for the same sale and must agree.
    /// </summary>
    [Theory]
    [MemberData(nameof(MidnightAgreementChanges))]
    public async Task An_agreement_that_changes_at_Sydney_midnight_is_charged_alike_by_the_dashboard_and_the_reports(
        string scenario, CommissionType oldType, decimal oldTerm, CommissionType newType, decimal newTerm, decimal expectedCommission)
    {
        await using var connection = await CreateSqliteAsync();
        await using (var seed = Db(connection))
        {
            seed.NayaxProcessingFeeRates.Add(new NayaxProcessingFeeRate
            {
                EffectiveFrom = new DateTime(2020, 1, 1),
                FeeExGst = .20m
            });
            seed.SiteCommissionAgreements.AddRange(
                Agreement(oldType, oldTerm, new DateTime(2025, 1, 1), new DateTime(2026, 3, 11)),
                Agreement(newType, newTerm, new DateTime(2026, 3, 12), null));
            seed.NayaxSales.Add(CardSale(1, TodayInSydney, settlementValue: 6m, costOfGoodsSold: 3m));
            await seed.SaveChangesAsync();
        }

        await using var db = Db(connection);
        var facts = await Store(db).GetFactsAsync(MachineId, SiteId, Time.Window, CancellationToken.None);
        var businessToday = new DateTime(2026, 3, 12);
        var commission = Assert.Single((await CommissionReport(db)
            .Handle(businessToday, businessToday, null, CancellationToken.None)).Rows);
        var transaction = Assert.Single((await new GetTransactionSalesReport(
                new EfTransactionSalesReportFactsProvider(db, Time.Calendar, Fleet()))
            .Handle(new TransactionSalesFilterDto(From: businessToday, To: businessToday), CancellationToken.None)).Rows);

        Assert.True(expectedCommission == commission.CommissionDue, $"{scenario}: Commission report {commission.CommissionDue}.");
        Assert.True(expectedCommission == transaction.CommissionAmount, $"{scenario}: Transactions report {transaction.CommissionAmount}.");
        Assert.False(facts.Today.ProfitInputs.ResolutionUnavailable, scenario);
        Assert.True(
            6m - 3m - expectedCommission == facts.Today.ProfitInputs.NetSalesBeforeFees,
            $"{scenario}: dashboard net sales {facts.Today.ProfitInputs.NetSalesBeforeFees}.");
        Assert.False(facts.StatusInputs.SiteCommissionCoverageAmbiguousOrMissing, scenario);
    }

    /// <summary>
    /// The coverage the profitability status is judged on uses the business date too: a sale at
    /// 01:00 Sydney on the first day of an agreement that starts that day is covered, although its
    /// UTC date is the day before the agreement starts.
    /// </summary>
    [Fact]
    public async Task An_agreement_starting_on_the_sales_Sydney_date_covers_it_although_its_UTC_date_is_earlier()
    {
        await using var connection = await CreateSqliteAsync();
        await using var db = Db(connection);
        db.NayaxProcessingFeeRates.Add(new NayaxProcessingFeeRate
        {
            EffectiveFrom = new DateTime(2020, 1, 1),
            FeeExGst = .20m
        });
        db.SiteCommissionAgreements.Add(Agreement(CommissionType.PerTransaction, 0.30m, new DateTime(2026, 3, 12), null));
        db.NayaxSales.Add(CardSale(1, TodayInSydney, settlementValue: 6m, costOfGoodsSold: 3m));
        await db.SaveChangesAsync();

        var facts = await Store(db).GetFactsAsync(MachineId, SiteId, Time.Window, CancellationToken.None);

        Assert.False(facts.StatusInputs.SiteCommissionCoverageAmbiguousOrMissing);
        Assert.False(facts.Today.ProfitInputs.ResolutionUnavailable);
        Assert.Equal(2.70m, facts.Today.ProfitInputs.NetSalesBeforeFees);
    }

    private static SiteCommissionAgreement Agreement(CommissionType type, decimal term, DateTime from, DateTime? to) =>
        type == CommissionType.PerTransaction
            ? new SiteCommissionAgreement
            {
                SiteId = SiteId,
                EffectiveFrom = from,
                EffectiveTo = to,
                CommissionType = CommissionType.PerTransaction,
                CommissionRate = null,
                Basis = null,
                AmountPerTransaction = term,
            }
            : new SiteCommissionAgreement
            {
                SiteId = SiteId,
                EffectiveFrom = from,
                EffectiveTo = to,
                CommissionType = CommissionType.Percentage,
                CommissionRate = term,
                Basis = CommissionBasis.GrossSales,
            };

    private static GetSiteCommissionReport CommissionReport(AppDbContext db) =>
        new(Fleet(), new EfSiteCommissionStore(db), new SiteNameResolver(), Time.Calendar);

    private static INayaxLynxClient Fleet()
    {
        var nayax = new Mock<INayaxLynxClient>();
        nayax.Setup(x => x.GetMachinesAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<NayaxMachine> { new() { MachineID = MachineId, CustomerID = SiteId } });
        return nayax.Object;
    }

    private static EfMachineDashboardFactsStore Store(AppDbContext db) =>
        new(db, TestFinancialUseCases.ProcessingFees(db, Time.Calendar), Time.Calendar);

    /// <summary>
    /// The production fee use case with every business-day period it was asked for recorded, so a
    /// period that must not consult the fee engine can be shown not to.
    /// </summary>
    private sealed class RecordingProcessingFees : IGetNayaxProcessingFees
    {
        private readonly IGetNayaxProcessingFees _inner;

        public RecordingProcessingFees(IGetNayaxProcessingFees inner) => _inner = inner;

        public List<NayaxProcessingFeeBusinessPeriod> Periods { get; } = [];

        public Task<NayaxProcessingFeeResult> Handle(
            DateTime fromDate, DateTime toDate, long? machineId, CancellationToken cancellationToken) =>
            _inner.Handle(fromDate, toDate, machineId, cancellationToken);

        public Task<NayaxProcessingFeeResult> HandleBusinessPeriod(
            NayaxProcessingFeeBusinessPeriod period, long? machineId, CancellationToken cancellationToken)
        {
            Periods.Add(period);
            return _inner.HandleBusinessPeriod(period, machineId, cancellationToken);
        }
    }

    private static NayaxSales CardSale(
        long transactionId, DateTime authorizationTimeUtc, decimal settlementValue, decimal costOfGoodsSold) =>
        new()
        {
            TransactionID = transactionId,
            MachineID = MachineId,
            SettlementValue = settlementValue,
            CostOfGoodsSold = costOfGoodsSold,
            PaymentMethod = "Credit Card",
            TransactionStatusId = NayaxTransactionStatusIds.Completed,
            MachineAuthorizationTime = authorizationTimeUtc
        };

    /// <summary>A completed card sale with no persisted COGS, which makes a period's profit unavailable.</summary>
    private static NayaxSales UncostedCardSale(
        long transactionId, DateTime authorizationTimeUtc, decimal settlementValue) =>
        new()
        {
            TransactionID = transactionId,
            MachineID = MachineId,
            SettlementValue = settlementValue,
            CostOfGoodsSold = null,
            PaymentMethod = "Credit Card",
            TransactionStatusId = NayaxTransactionStatusIds.Completed,
            MachineAuthorizationTime = authorizationTimeUtc
        };

    private static NayaxSales RefundedCardSale(
        long transactionId, DateTime authorizationTimeUtc, decimal settlementValue) =>
        new()
        {
            TransactionID = transactionId,
            MachineID = MachineId,
            SettlementValue = settlementValue,
            CostOfGoodsSold = 1m,
            PaymentMethod = "Credit Card",
            TransactionStatusId = NayaxTransactionStatusIds.Refunded,
            MachineAuthorizationTime = authorizationTimeUtc
        };

    private static async Task<SqliteConnection> CreateSqliteAsync()
    {
        var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var setup = Db(connection);
        await setup.Database.EnsureCreatedAsync();
        return connection;
    }

    private static AppDbContext Db(SqliteConnection connection) =>
        TestAppDbContext.Unrestricted(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options);
}
