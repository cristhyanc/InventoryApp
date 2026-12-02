namespace Inventory.Application.Reporting.Daily;

public record DailyReportRowDto(
    DateTime Date,
    decimal Sales,
    decimal Quantity,
    decimal? CostOfGoods,
    decimal? GrossProfit,
    int TransactionCount,
    decimal GrossSales = 0m,
    decimal CardSales = 0m,
    decimal CashSales = 0m,
    decimal AverageSale = 0m,
    bool IsCogsComplete = true,
    int UncostedTransactionCount = 0,
    decimal UncostedSalesAmount = 0m,
    decimal? GrossMarginPercent = null,
    decimal NayaxFeesExGst = 0m,
    decimal NayaxFeesIncludingGst = 0m,
    decimal NayaxFeesGst = 0m,
    decimal ImportedReimbursement = 0m,
    decimal NetReimbursement = 0m,
    bool IsReconciled = false,
    string ReconciliationStatus = "Unavailable",
    int CompletedTransactionCount = 0,
    int PendingTransactionCount = 0,
    int DeclinedOrCancelledTransactionCount = 0,
    int RefundedTransactionCount = 0,
    int UnknownStatusTransactionCount = 0,
    string NayaxFeeSource = "None",
    int ExcludedByReviewTransactionCount = 0)
{
    public decimal PartialCostOfGoods { get; init; }

    /// <summary>
    /// The day's card sales less its Nayax processing fees and the GST on them: what a payout
    /// settling this day alone should pay, from the shared reimbursement rule (issue #1262).
    /// </summary>
    public decimal ExpectedReimbursement { get; init; }

    /// <summary>
    /// The imported net payout (<see cref="NetReimbursement"/>) less <see cref="ExpectedReimbursement"/>,
    /// signed; <c>null</c> when no payout settles this day alone - including a "Period only" day,
    /// which has no per-day difference.
    /// </summary>
    public decimal? ReimbursementDifference { get; init; }
}
