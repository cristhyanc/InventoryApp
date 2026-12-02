namespace Inventory.Application.Reporting.Reconciliation;

/// <summary>
/// The reconciliation over the report's matched payout periods only (issue #1262): card sales,
/// Nayax's gross, fees, expected and actual net reimbursement and their differences are all summed
/// over the same periods, so a range holding days Nayax has not paid yet is not a mismatch. The
/// range-wide <see cref="TotalVendingSales"/>, <see cref="CardSales"/> and <see cref="CashSales"/>
/// still cover every sale, and the card sales outside the compared periods are reported in
/// <see cref="NotYetReimbursedCardSales"/> and <see cref="PartlyCoveredPayoutCardSales"/>.
/// </summary>
public record ReconciliationTotalsDto(
    decimal TotalVendingSales,
    decimal CardSales,
    decimal CashSales,
    decimal CardTransactionSales,
    decimal NayaxReportedGrossCardSales,
    int CardTransactionCount,
    int NayaxReportedCardTransactionCount,
    int CountDifference,
    decimal GrossDifference,
    decimal ProcessingFeesExGst,
    decimal FeeGst,
    decimal OtherFees,
    decimal Adjustments,
    decimal ExpectedNetReimbursement,
    decimal ActualNetReimbursement,
    decimal? SettlementDifference,
    string GrossStatus,
    string SettlementStatus,
    string Status)
{
    public int TotalTransactionCount { get; init; }
    public int CashTransactionCount { get; init; }
    public bool AdjustmentsSupported { get; init; }

    /// <summary>
    /// Recorded card sales in the requested range whose business date no imported Nayax
    /// reimbursement covers at all (issue #1262): sales Nayax has not paid out yet, or whose payout
    /// has not been imported. They are outside every compared period, so they are reported here
    /// rather than counted as a difference against the matched payouts.
    /// </summary>
    public decimal NotYetReimbursedCardSales { get; init; }

    /// <summary>
    /// Recorded card sales in the requested range that an imported payout does cover, but a payout
    /// whose own period extends past the range, so it is not one of this report's matched periods
    /// (issue #1253's rule) and is compared with nothing here (issue #1262).
    /// </summary>
    public decimal PartlyCoveredPayoutCardSales { get; init; }
}
