using Inventory.Domain.Reporting.Daily;
using Xunit;

namespace InventoryApi.Tests.Domain.Reporting.Daily;

public class DailyRowPolicyTests
{
    private static DailyRowInputs Complete(
        decimal grossSales = 100m,
        int transactionCount = 10,
        decimal partialCostOfGoods = 40m,
        bool isCogsComplete = true,
        decimal cardSales = 80m,
        decimal feesIncludingGst = 2.2m,
        decimal? netReimbursement = 77.8m,
        bool hasImportedReimbursement = true,
        bool hasPeriodOnlyImportedData = false,
        bool hasDataQualityWarning = false,
        decimal tolerance = 0.01m) => new(
        GrossSales: grossSales,
        TransactionCount: transactionCount,
        PartialCostOfGoods: partialCostOfGoods,
        IsCogsComplete: isCogsComplete,
        CardSales: cardSales,
        FeesIncludingGst: feesIncludingGst,
        NetReimbursement: netReimbursement,
        HasImportedReimbursement: hasImportedReimbursement,
        HasPeriodOnlyImportedData: hasPeriodOnlyImportedData,
        HasDataQualityWarning: hasDataQualityWarning,
        Tolerance: tolerance);

    [Fact]
    public void Complete_cogs_returns_gross_profit_margin_and_reconciled_status()
    {
        var result = DailyRowPolicy.Calculate(Complete());

        Assert.Equal(40m, result.CostOfGoods);
        Assert.Equal(60m, result.GrossProfit);
        Assert.Equal(60m, result.GrossMarginPercent);
        Assert.Equal(10m, result.AverageSale);
        Assert.True(result.IsReconciled);
        Assert.Equal("Reconciled", result.ReconciliationStatus);
    }

    [Fact]
    public void Incomplete_cogs_makes_cost_profit_and_margin_null_but_still_computes_average()
    {
        var result = DailyRowPolicy.Calculate(Complete(isCogsComplete: false));

        Assert.Null(result.CostOfGoods);
        Assert.Null(result.GrossProfit);
        Assert.Null(result.GrossMarginPercent);
        Assert.Equal(10m, result.AverageSale);
    }

    [Fact]
    public void Zero_transactions_does_not_throw_and_reports_zero_average()
    {
        var result = DailyRowPolicy.Calculate(Complete(grossSales: 0m, transactionCount: 0, partialCostOfGoods: 0m));

        Assert.Equal(0m, result.AverageSale);
        Assert.Equal(0m, result.GrossMarginPercent);
    }

    [Fact]
    public void No_imported_reimbursement_and_no_period_only_data_is_pending_and_not_reconciled()
    {
        var result = DailyRowPolicy.Calculate(Complete(hasImportedReimbursement: false, netReimbursement: 0m));

        Assert.False(result.IsReconciled);
        Assert.Equal("Pending", result.ReconciliationStatus);
    }

    /// <summary>
    /// Issue #1262 (audit REP-04): a day with real card sales settled only by a multi-day payout has
    /// nothing of its own to compare. It used to compute card sales less zero and report a
    /// mismatch before looking at the period-only flag; it is now "Period only" with no difference.
    /// </summary>
    [Fact]
    public void A_day_with_card_sales_covered_only_by_a_multi_day_payout_is_period_only_with_no_difference()
    {
        var result = DailyRowPolicy.Calculate(Complete(
            cardSales: 50m, netReimbursement: 0m, hasImportedReimbursement: false, hasPeriodOnlyImportedData: true));

        Assert.False(result.IsReconciled);
        Assert.Equal("Period only", result.ReconciliationStatus);
        Assert.NotEqual("Mismatch", result.ReconciliationStatus);
        Assert.Null(result.ReimbursementDifference);
    }

    /// <summary>
    /// Issue #1262 (audit REP-03): the issue's fixture day. A $100 card sale, a single-day payout
    /// with a $2.50 fee plus $0.25 GST that paid $97.25 is reconciled, not a $2.75 mismatch.
    /// </summary>
    [Fact]
    public void A_single_day_payout_net_of_fees_and_fee_gst_reconciles()
    {
        var result = DailyRowPolicy.Calculate(Complete(
            cardSales: 100m, feesIncludingGst: 2.75m, netReimbursement: 97.25m));

        Assert.True(result.IsReconciled);
        Assert.Equal("Reconciled", result.ReconciliationStatus);
        Assert.Equal(97.25m, result.ExpectedReimbursement);
        Assert.Equal(0m, result.ReimbursementDifference);
    }

    [Fact]
    public void A_day_with_its_own_payout_and_a_longer_one_is_compared_but_only_as_a_warning()
    {
        var result = DailyRowPolicy.Calculate(Complete(hasPeriodOnlyImportedData: true));

        Assert.True(result.IsReconciled);
        Assert.Equal("Warning", result.ReconciliationStatus);
        Assert.Equal(0m, result.ReimbursementDifference);
    }

    [Fact]
    public void Difference_beyond_tolerance_is_a_mismatch()
    {
        var result = DailyRowPolicy.Calculate(Complete(cardSales: 80m, netReimbursement: 70m));

        Assert.False(result.IsReconciled);
        Assert.Equal("Mismatch", result.ReconciliationStatus);
    }

    [Fact]
    public void Difference_exactly_at_tolerance_boundary_is_reconciled()
    {
        var result = DailyRowPolicy.Calculate(Complete(cardSales: 80.01m, netReimbursement: 77.8m, tolerance: 0.01m));

        Assert.True(result.IsReconciled);
        Assert.Equal("Reconciled", result.ReconciliationStatus);
    }

    [Fact]
    public void Data_quality_warning_surfaces_as_warning_status_even_when_reconciled()
    {
        var result = DailyRowPolicy.Calculate(Complete(hasDataQualityWarning: true));

        Assert.True(result.IsReconciled);
        Assert.Equal("Warning", result.ReconciliationStatus);
    }

    /// <summary>
    /// Review of PR #1405: a machine-filtered day has a single-day payout but no net amount for the
    /// machine (Nayax's Total is account-level), so it is not compared at all.
    /// </summary>
    [Fact]
    public void A_payout_with_no_net_for_this_scope_is_not_comparable_rather_than_a_mismatch()
    {
        var result = DailyRowPolicy.Calculate(Complete(cardSales: 100m, netReimbursement: null));

        Assert.False(result.IsReconciled);
        Assert.Equal("Not comparable", result.ReconciliationStatus);
        Assert.Null(result.ReimbursementDifference);
    }
}
