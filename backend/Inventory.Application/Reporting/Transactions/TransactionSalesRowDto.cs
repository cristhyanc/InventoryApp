namespace Inventory.Application.Reporting.Transactions;

public record TransactionSalesRowDto(
    DateTime TransactionDate, long TransactionId, long MachineId, string MachineName,
    long? SiteId, string? SiteName, long? ProductId, string ProductName,
    string PaymentType, string? RawPaymentMethod, decimal Sale,
    decimal? NayaxProductCostPrice, decimal? UnitCostAtSale, decimal? CostOfGoods,
    string CostingStatus, string CostSource,
    decimal? GrossProfit, decimal? GrossMarginPercent, decimal? DirectProfit, decimal? DirectMarginPercent,
    decimal? FeeExGst, decimal? FeeGst, decimal? FeeIncGst, string FeeSource,
    decimal? CommissionRate, string? CommissionBasis, decimal? CommissionAmount,
    int? TransactionStatusId, string TransactionStatus, bool IsCompleted,
    // The covering agreement's type ("Percentage" or "PerTransaction") and, for a per-transaction
    // agreement, the amount it charges per transaction (issue #1420). Both null when no agreement
    // covers the row; CommissionRate and CommissionBasis are null for a per-transaction agreement.
    string? CommissionType = null, decimal? AmountPerTransaction = null,
    // Whether more than one agreement covers this sale, because the site is paid several parties
    // (issue #1421). CommissionAmount is then the total of them and CommissionRate, CommissionBasis,
    // CommissionType and AmountPerTransaction are all null, because one of each could only describe
    // one party. A row covered by one agreement is unchanged.
    bool HasMultipleCommissionAgreements = false);
