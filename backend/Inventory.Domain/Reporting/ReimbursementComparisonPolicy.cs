namespace Inventory.Domain.Reporting;

/// <summary>
/// Already-aggregated facts for one reimbursement comparison: a day (Daily report), a range
/// (Bookkeeping, and the Reporting Dashboard that republishes it) or an imported payout period and
/// its totals (Reconciliation). Carries no query or persistence behavior.
/// </summary>
/// <param name="CardSales">
/// The recorded card sales of completed transactions in the compared scope. Never cash: cash is
/// outside the Nayax cashless settlement and is never reconciled against a payout.
/// </param>
/// <param name="FeesIncludingGst">
/// The Nayax fees the payout deducts plus the GST on them: the ex-GST fees and the fee GST added
/// together, which callers keep as separate figures everywhere else.
/// </param>
/// <param name="ActualNetReimbursement">
/// The imported payout's <c>Total</c>, which is the net amount Nayax paid (the repository owner's
/// decision of 14 November 2026), or <c>null</c> when no payout settles exactly this scope - which
/// is "nothing to compare against", never a payout of zero.
/// </param>
/// <param name="IsPeriodOnly">
/// Whether the scope is settled only by a payout whose own period also covers days outside it: a
/// day inside a multi-day payout, or a range that cuts a payout period. Such a payout can explain
/// an absent actual, but its total is never compared with this scope's expectation.
/// </param>
/// <param name="Warning">
/// Whether the compared figures are provisional (uncosted or unknown-method sales, pending rows, an
/// unallocated machine filter); a matching comparison is then reported as a warning, not reconciled.
/// </param>
/// <param name="Adjustments">
/// Reimbursement adjustments the payout deducts. The imported model carries none, so every caller
/// passes zero today; it is an input so the one formula keeps its place for them.
/// </param>
/// <param name="IsActualNotAllocated">
/// Whether a payout settles the scope's period but its net <c>Total</c> is not allocated to the
/// scope: a machine-filtered scope, because Nayax pays one account-level net amount and the import
/// carries no authoritative per-machine net. The caller then passes no actual, and the result is
/// <see cref="ReimbursementComparisonPolicy.NotComparableStatus"/> - never a payout of zero, a
/// prorated share, or the account's whole Total compared with one machine's sales.
/// </param>
public readonly record struct ReimbursementComparisonInputs(
    decimal CardSales,
    decimal FeesIncludingGst,
    decimal? ActualNetReimbursement,
    bool IsPeriodOnly = false,
    bool Warning = false,
    decimal Adjustments = 0m,
    bool IsActualNotAllocated = false);

/// <param name="ExpectedNetReimbursement">Card sales less fees, GST on fees and adjustments.</param>
/// <param name="ActualNetReimbursement">The imported net payout compared, or <c>null</c>.</param>
/// <param name="Difference">
/// Actual less expected, signed: negative means Nayax paid less than the recorded card sales and
/// fees lead you to expect. <c>null</c> whenever there was no actual to compare against.
/// </param>
/// <param name="IsReconciled">The difference exists and lies within the tolerance.</param>
/// <param name="Status">One of the statuses this policy names.</param>
public readonly record struct ReimbursementComparisonResult(
    decimal ExpectedNetReimbursement,
    decimal? ActualNetReimbursement,
    decimal? Difference,
    bool IsReconciled,
    string Status);

/// <summary>
/// The one expected-versus-actual Nayax reimbursement rule (issue #1262). The Daily report, the
/// Bookkeeping report (and with it the Reporting Dashboard) and the Reconciliation report all call
/// it, so the same reimbursed day or period gets the same expected amount, the same difference and
/// the same status in every report and every export.
///
/// <para>Expected net reimbursement is the scope's recorded <b>card sales</b> less the fees the
/// payout deducts, the GST on those fees and any adjustments, and it is compared with the imported
/// <c>Total</c> as the net payout. It is deliberately built from the application's own card sales
/// and never from the gross Nayax reports: a difference between those two gross figures is a
/// separate check the Reconciliation report keeps visible on its own (<see cref="GrossStatus"/>),
/// and it must also show up here as a settlement difference rather than being cancelled out by
/// computing the expectation from Nayax's own gross.</para>
///
/// <para>Before issue #1262 there were three rules: Daily compared card sales with the net payout
/// (so every day with a fee was a mismatch), Reconciliation compared Nayax's reported gross less
/// fees with it, and Bookkeeping card sales less fees including GST. They could not agree.</para>
/// </summary>
public static class ReimbursementComparisonPolicy
{
    /// <summary>
    /// A comparison is reconciled only when the absolute difference is at most $0.01
    /// (AGENTS.md § Reimbursements and reconciliation).
    /// </summary>
    public const decimal Tolerance = 0.01m;

    /// <summary>No imported payout relates to the compared scope at all.</summary>
    public const string PendingStatus = "Pending";

    /// <summary>
    /// Only a payout that also settles days outside the compared scope relates to it, so there is
    /// nothing to compare: a day inside a multi-day payout, or a range that cuts a payout period.
    /// No difference is computed, and the status is never a mismatch.
    /// </summary>
    public const string PeriodOnlyStatus = "Period only";

    /// <summary>
    /// A payout settles the scope's period, but its net amount is not allocated to the scope (a
    /// selected machine), so there is no measured actual to compare: no difference is computed, and
    /// the status is never a mismatch.
    /// </summary>
    public const string NotComparableStatus = "Not comparable";

    /// <summary>Compared, within the tolerance, and nothing provisional about the figures.</summary>
    public const string ReconciledStatus = "Reconciled";

    /// <summary>Compared and within the tolerance, but the figures behind it are provisional.</summary>
    public const string WarningStatus = "Warning";

    /// <summary>Compared, and the difference is larger than the tolerance.</summary>
    public const string MismatchStatus = "Mismatch";

    /// <summary>Compares one scope's expected net reimbursement with its imported net payout.</summary>
    /// <param name="inputs">The scope's already-aggregated facts.</param>
    /// <param name="tolerance">The tolerance to apply; reports use <see cref="Tolerance"/>.</param>
    public static ReimbursementComparisonResult Compare(ReimbursementComparisonInputs inputs, decimal tolerance = Tolerance)
    {
        var expected = inputs.CardSales - inputs.FeesIncludingGst - inputs.Adjustments;
        var actual = inputs.ActualNetReimbursement;
        decimal? difference = actual.HasValue ? actual.Value - expected : null;
        var isWithinTolerance = difference.HasValue && IsWithinTolerance(difference.Value, tolerance);
        var status = !actual.HasValue && inputs.IsActualNotAllocated
            ? NotComparableStatus
            : StatusFor(actual.HasValue, isWithinTolerance, inputs.IsPeriodOnly, inputs.Warning);
        return new ReimbursementComparisonResult(expected, actual, difference, isWithinTolerance, status);
    }

    /// <summary>
    /// The status of the Reconciliation report's separate gross check: the application's recorded
    /// card sales against the gross card sales Nayax reported for the same payout period, in the
    /// same vocabulary and with the same tolerance as the reimbursement comparison. It is kept apart
    /// from <see cref="Compare"/> so a gross difference stays visible on its own.
    /// </summary>
    public static string GrossStatus(bool hasImported, decimal grossDifference, bool warning, decimal tolerance = Tolerance) =>
        StatusFor(hasImported, IsWithinTolerance(grossDifference, tolerance), isPeriodOnly: false, warning);

    /// <summary>
    /// One status for several comparisons of the same scope, most serious first: any mismatch, then
    /// anything not yet comparable, then any warning; reconciled only when every part is.
    /// </summary>
    public static string Combine(params string[] statuses) =>
        SeverityOrder.FirstOrDefault(statuses.Contains) ?? ReconciledStatus;

    /// <summary>The statuses <see cref="Combine"/> reports in preference to a reconciled one, most serious first.</summary>
    private static readonly string[] SeverityOrder = [MismatchStatus, PendingStatus, PeriodOnlyStatus, NotComparableStatus, WarningStatus];

    /// <summary>Whether a signed difference lies within the tolerance, inclusive.</summary>
    public static bool IsWithinTolerance(decimal difference, decimal tolerance) =>
        Math.Abs(difference) <= Math.Abs(tolerance);

    /// <summary>
    /// The one status rule, as the questions it answers in order: was there an actual to compare
    /// and did it agree (and were the figures final); and, when there was none, is the scope
    /// covered only by a longer payout period or by no payout at all.
    /// </summary>
    private static string StatusFor(bool hasActual, bool isWithinTolerance, bool isPeriodOnly, bool warning)
    {
        if (!hasActual)
            return isPeriodOnly ? PeriodOnlyStatus : PendingStatus;

        if (!isWithinTolerance)
            return MismatchStatus;

        return warning ? WarningStatus : ReconciledStatus;
    }
}
