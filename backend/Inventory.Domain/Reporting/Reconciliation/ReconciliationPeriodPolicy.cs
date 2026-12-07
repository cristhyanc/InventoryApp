namespace Inventory.Domain.Reporting.Reconciliation;

/// <summary>
/// Already-aggregated facts for one reconciliation period (a matched imported reimbursement
/// period, or the single fallback period used when none matched) needed to compute its gross and
/// settlement difference/status. Contains no EF query shapes or Include graphs: those live in the
/// Application-owned facts port and its temporary EF adapter.
/// </summary>
public readonly record struct ReconciliationPeriodInputs(
    decimal CardSales,
    int CardTransactionCount,
    decimal ReportedGross,
    int ReportedCount,
    decimal ProcessingFeesExGst,
    decimal FeeGst,
    decimal OtherFees,
    decimal Adjustments,
    decimal ActualNetReimbursement,
    bool HasImported,
    bool Warning,
    decimal Tolerance);

/// <summary>
/// One period's (or the totals') reconciliation result. <c>SettlementDifference</c> is actual net
/// reimbursement less expected, signed as in every other report (issue #1262), or <c>null</c> for a
/// period no imported payout settles: there is nothing to compare against.
/// </summary>
public readonly record struct ReconciliationPeriodResult(
    int CountDifference,
    decimal GrossDifference,
    string GrossStatus,
    decimal ExpectedNetReimbursement,
    decimal? SettlementDifference,
    string SettlementStatus,
    string OverallStatus);

/// <summary>
/// The reconciliation report's two checks for one period, or for the report's totals over its
/// matched periods.
///
/// <para>The <b>settlement</b> check is the shared <see cref="ReimbursementComparisonPolicy"/>
/// (issue #1262): the period's recorded card sales less processing fees, other fees, fee GST and
/// adjustments, compared with the imported <c>Total</c> as the net payout - the same expectation
/// and status the Daily and Bookkeeping reports publish. The <b>gross</b> check compares the same
/// recorded card sales with the gross card sales Nayax reported, and is kept apart so that a
/// difference between the application's sales and Nayax's gross stays visible on its own; it can
/// never be hidden by the settlement check, because the expectation is built from recorded card
/// sales rather than from Nayax's gross. <see cref="ReconciliationPeriodResult.OverallStatus"/>
/// combines the two.</para>
///
/// <para>Expected-net and both differences are linear in their inputs, so applying this policy to
/// the matched periods' summed facts gives the same totals as summing each period's own
/// result.</para>
/// </summary>
public static class ReconciliationPeriodPolicy
{
    public static ReconciliationPeriodResult Calculate(ReconciliationPeriodInputs inputs)
    {
        var countDifference = inputs.CardTransactionCount - inputs.ReportedCount;
        var grossDifference = inputs.CardSales - inputs.ReportedGross;
        var grossStatus = ReimbursementComparisonPolicy.GrossStatus(inputs.HasImported, grossDifference, inputs.Warning, inputs.Tolerance);
        var settlement = ReimbursementComparisonPolicy.Compare(new ReimbursementComparisonInputs(
            CardSales: inputs.CardSales,
            FeesIncludingGst: inputs.ProcessingFeesExGst + inputs.OtherFees + inputs.FeeGst,
            ActualNetReimbursement: inputs.HasImported ? inputs.ActualNetReimbursement : null,
            Warning: inputs.Warning,
            Adjustments: inputs.Adjustments),
            inputs.Tolerance);
        return new ReconciliationPeriodResult(
            countDifference, grossDifference, grossStatus, settlement.ExpectedNetReimbursement, settlement.Difference,
            settlement.Status, ReimbursementComparisonPolicy.Combine(grossStatus, settlement.Status));
    }
}
