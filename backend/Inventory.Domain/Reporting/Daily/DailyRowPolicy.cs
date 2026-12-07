namespace Inventory.Domain.Reporting.Daily;

/// <summary>
/// Already-aggregated facts for one calendar day, needed to determine that day's profit, margin,
/// average sale, and reconciliation status against its imported card reimbursement. Carries no
/// query or persistence behavior.
/// </summary>
public readonly record struct DailyRowInputs(
    decimal GrossSales,
    int TransactionCount,
    decimal PartialCostOfGoods,
    bool IsCogsComplete,
    decimal CardSales,
    decimal FeesIncludingGst,
    decimal? NetReimbursement,
    bool HasImportedReimbursement,
    bool HasPeriodOnlyImportedData,
    bool HasDataQualityWarning,
    decimal Tolerance);

public readonly record struct DailyRowResult(
    decimal? CostOfGoods,
    decimal? GrossProfit,
    decimal AverageSale,
    decimal? GrossMarginPercent,
    bool IsReconciled,
    string ReconciliationStatus,
    decimal ExpectedReimbursement,
    decimal? ReimbursementDifference);

/// <summary>
/// Computes one daily report row's profit/margin and reconciliation status. Mirrors
/// <see cref="Bookkeeping.BookkeepingProfitPolicy"/>'s role for the bookkeeping report.
///
/// <para>The reimbursement comparison is not decided here: it is the shared
/// <see cref="ReimbursementComparisonPolicy"/> every report calls (issue #1262). A day is compared
/// only with a payout that settles that day alone, as its net <c>Total</c>; a day settled only by a
/// multi-day payout is <see cref="ReimbursementComparisonPolicy.PeriodOnlyStatus"/> with no
/// per-day difference, because a week's payout is not one day's money.</para>
/// </summary>
public static class DailyRowPolicy
{
    public static DailyRowResult Calculate(DailyRowInputs inputs)
    {
        decimal? costOfGoods = inputs.IsCogsComplete ? inputs.PartialCostOfGoods : null;
        decimal? grossProfit = inputs.IsCogsComplete
            ? ReportingCalculations.GrossProfit(inputs.GrossSales, inputs.PartialCostOfGoods)
            : null;
        decimal? marginPercent = inputs.IsCogsComplete
            ? ReportingCalculations.MarginPercent(inputs.GrossSales, inputs.PartialCostOfGoods)
            : null;
        var averageSale = ReportingCalculations.Average(inputs.GrossSales, inputs.TransactionCount);

        // A day that also lies inside a multi-day payout is still compared with its own single-day
        // payout, but the overlap makes the result provisional rather than reconciled. A day whose
        // single-day payout has no net amount for this scope (a machine filter: Nayax's Total is
        // account-level) is not compared at all rather than compared with the account's Total.
        var isNetNotAllocated = inputs.HasImportedReimbursement && !inputs.NetReimbursement.HasValue;
        var comparison = ReimbursementComparisonPolicy.Compare(new ReimbursementComparisonInputs(
            CardSales: inputs.CardSales,
            FeesIncludingGst: inputs.FeesIncludingGst,
            ActualNetReimbursement: inputs.HasImportedReimbursement ? inputs.NetReimbursement : null,
            IsPeriodOnly: inputs.HasPeriodOnlyImportedData,
            Warning: inputs.HasDataQualityWarning ||
                (inputs.HasImportedReimbursement && inputs.HasPeriodOnlyImportedData),
            IsActualNotAllocated: isNetNotAllocated),
            inputs.Tolerance);

        return new DailyRowResult(costOfGoods, grossProfit, averageSale, marginPercent,
            comparison.IsReconciled, comparison.Status, comparison.ExpectedNetReimbursement, comparison.Difference);
    }
}
