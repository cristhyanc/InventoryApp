using Inventory.Domain.Reporting;

namespace Inventory.Domain.FinancialConfiguration;

public enum NayaxPaymentType
{
    Card,
    Cash,
    Unknown
}

public enum NayaxTransactionStatus
{
    Unknown,
    Completed,
    Pending,
    Refunded,
    CancelledOrDeclined,

    // A status-12 sale that issue #1105's review keeps out of every completed-sale total: contradicted
    // by the business's own Nayax lastSales, or excluded by the business Owner. Only
    // Inventory.Domain.NayaxSqs.NayaxSaleCountingPolicy.Classify ever answers it; the transaction
    // status alone never does. Appended last so no persisted or serialized ordinal moves.
    ExcludedByReview
}

public enum CommissionFrequency
{
    None,
    Monthly,
    Quarterly
}

public enum CommissionBasis
{
    GrossSales,
    CardSales,
    SalesExGst
}

/// <summary>
/// How a site commission agreement charges commission (issue #1420). Persisted and serialized as its
/// ordinal, so <see cref="Percentage"/> is <c>0</c> - the value every agreement that existed before
/// this type did is migrated to, and the value a request that names no type is read as.
/// </summary>
public enum CommissionType
{
    /// <summary>
    /// A rate applied to the sales of the agreement's <see cref="CommissionBasis"/>; the only kind of
    /// agreement there was before issue #1420.
    /// </summary>
    Percentage = 0,

    /// <summary>
    /// A fixed amount owed once for every completed sale the agreement covers, card and cash alike,
    /// except a completed sale worth $0.00 (issue #1420, the repository owner's decisions of 15
    /// December 2026). It has no rate and no basis.
    /// </summary>
    PerTransaction = 1
}

/// <summary>
/// One effective-dated site commission agreement.
///
/// <para>Its terms depend on <see cref="CommissionType"/> (issue #1420): a
/// <see cref="FinancialConfiguration.CommissionType.Percentage"/> agreement carries a
/// <see cref="CommissionRate"/> and a <see cref="Basis"/> and no <see cref="AmountPerTransaction"/>;
/// a <see cref="FinancialConfiguration.CommissionType.PerTransaction"/> agreement carries an
/// <see cref="AmountPerTransaction"/> and neither a rate nor a basis.
/// <see cref="SiteCommissionAgreementTermsPolicy"/> is the rule a new agreement is checked against,
/// and <see cref="SiteCommissionCalculator"/> the one formula either kind is charged by.</para>
/// </summary>
public sealed record CommissionAgreement(
    int Id,
    long SiteId,
    DateTime EffectiveFrom,
    DateTime? EffectiveTo,
    decimal? CommissionRate,
    CommissionFrequency Frequency,
    CommissionBasis? Basis,
    int? PaymentDueDaysAfterPeriodEnd,
    DateTime CreatedAt,
    DateTime UpdatedAt,
    CommissionType CommissionType = CommissionType.Percentage,
    decimal? AmountPerTransaction = null);

public readonly record struct EffectiveNayaxFeeRate(DateTime EffectiveFrom, decimal FeeExGst);

public static class EffectiveFinancialConfiguration
{
    public static CommissionAgreement? ResolveAgreement(
        IEnumerable<CommissionAgreement> agreements,
        long siteId,
        DateTime effectiveAt)
    {
        var matches = agreements.Where(x =>
            x.SiteId == siteId &&
            x.EffectiveFrom.Date <= effectiveAt.Date &&
            (!x.EffectiveTo.HasValue || x.EffectiveTo.Value.Date >= effectiveAt.Date)).ToList();

        return matches.Count switch
        {
            0 => null,
            1 => matches[0],
            _ => throw new InvalidOperationException(
                $"Multiple site commission agreements cover site {siteId} on {effectiveAt:yyyy-MM-dd}.")
        };
    }

    public static EffectiveNayaxFeeRate? ResolveNayaxFeeRate(
        IEnumerable<EffectiveNayaxFeeRate> rates,
        DateTime effectiveAt) =>
        rates
            .Where(x => x.EffectiveFrom.Date <= effectiveAt.Date)
            .OrderByDescending(x => x.EffectiveFrom)
            .Select(x => (EffectiveNayaxFeeRate?)x)
            .FirstOrDefault();
}

/// <summary>
/// The one site commission formula (issue #1420 kept it one). Every caller passes it a
/// <em>completed</em> sale - the completed-sale rule that excludes refunded, cancelled, pending and
/// excluded-by-review sales is applied before a sale reaches here - and the agreement that covers that
/// sale's business date.
///
/// <list type="bullet">
/// <item><see cref="CommissionType.Percentage"/>: the sale's eligible amount under the agreement's
/// basis, times its rate - unchanged from before issue #1420.</item>
/// <item><see cref="CommissionType.PerTransaction"/>: the agreement's amount per transaction when the
/// sale is charged (<see cref="ChargesTransaction"/>), and nothing otherwise, so a period's
/// commission is the number of charged sales times that amount.</item>
/// </list>
/// </summary>
public static class SiteCommissionCalculator
{
    public static decimal EligibleSales(CommissionBasis basis, decimal sale, NayaxPaymentType paymentType) =>
        basis switch
        {
            CommissionBasis.CardSales => paymentType == NayaxPaymentType.Card ? sale : 0m,
            CommissionBasis.SalesExGst => sale - ReportingCalculations.GstFromInclusive(sale),
            _ => sale
        };

    /// <summary>
    /// The part of one completed sale the agreement's commission is measured on. For a percentage
    /// agreement that is the sale under its basis; a per-transaction agreement has no basis, so it is
    /// the whole value of a sale it charges and nothing for one it does not.
    /// </summary>
    public static decimal EligibleSales(CommissionAgreement agreement, decimal sale, NayaxPaymentType paymentType)
    {
        ArgumentNullException.ThrowIfNull(agreement);
        if (agreement.CommissionType != CommissionType.PerTransaction)
            return EligibleSales(agreement.Basis ?? CommissionBasis.GrossSales, sale, paymentType);
        return ChargesTransaction(agreement, sale) ? sale : 0m;
    }

    /// <summary>
    /// Whether a per-transaction agreement charges its amount on this completed sale: every completed
    /// sale does, card and cash alike, except one worth $0.00 or less - no commission on a free or test
    /// vend (the repository owner's decision of 15 December 2026). A percentage agreement charges no
    /// transaction.
    /// </summary>
    public static bool ChargesTransaction(CommissionAgreement agreement, decimal sale)
    {
        ArgumentNullException.ThrowIfNull(agreement);
        return agreement.CommissionType == CommissionType.PerTransaction && sale > 0m;
    }

    public static decimal CommissionAmount(CommissionAgreement agreement, decimal sale, NayaxPaymentType paymentType)
    {
        ArgumentNullException.ThrowIfNull(agreement);
        if (agreement.CommissionType != CommissionType.PerTransaction)
            return EligibleSales(agreement.Basis ?? CommissionBasis.GrossSales, sale, paymentType) * (agreement.CommissionRate ?? 0m);
        return ChargesTransaction(agreement, sale) ? agreement.AmountPerTransaction ?? 0m : 0m;
    }
}

public static class PaymentMethodClassifier
{
    public static NayaxPaymentType Classify(string? paymentMethod, string? recognitionDescription = null)
    {
        var result = ClassifySingle(paymentMethod);
        return result == NayaxPaymentType.Unknown ? ClassifySingle(recognitionDescription) : result;
    }

    private static NayaxPaymentType ClassifySingle(string? paymentMethod)
    {
        var value = paymentMethod?.Trim().ToLowerInvariant() ?? string.Empty;
        return value switch
        {
            "cash" => NayaxPaymentType.Cash,
            "credit card" or "prepaid credit" => NayaxPaymentType.Card,
            _ when value.Contains("cash") => NayaxPaymentType.Cash,
            _ when value.Contains("credit") || value.Contains("card") => NayaxPaymentType.Card,
            _ => NayaxPaymentType.Unknown
        };
    }
}

public static class NayaxTransactionStatusIds
{
    public const int Completed = 12;
    public const int CancelledOrDeclined26 = 26;
    public const int CashlessCancelledProductNotDispensed = 28;
    public const int CancelledOrDeclined31 = 31;
    public const int PendingSettlementNotFinal = 55;
    public const int Refunded = 62;
    public const int PendingBatch = 80;
    public const int CancelledOrDeclined250 = 250;
}

public static class NayaxTransactionStatusClassifier
{
    public static NayaxTransactionStatus Classify(int? transactionStatusId) =>
        transactionStatusId switch
        {
            NayaxTransactionStatusIds.Completed => NayaxTransactionStatus.Completed,
            NayaxTransactionStatusIds.PendingSettlementNotFinal or NayaxTransactionStatusIds.PendingBatch => NayaxTransactionStatus.Pending,
            NayaxTransactionStatusIds.Refunded => NayaxTransactionStatus.Refunded,
            NayaxTransactionStatusIds.CancelledOrDeclined26 or
            NayaxTransactionStatusIds.CashlessCancelledProductNotDispensed or
            NayaxTransactionStatusIds.CancelledOrDeclined31 or
            NayaxTransactionStatusIds.CancelledOrDeclined250 => NayaxTransactionStatus.CancelledOrDeclined,
            _ => NayaxTransactionStatus.Unknown
        };

    public static bool IsCompletedSale(int? transactionStatusId) =>
        Classify(transactionStatusId) == NayaxTransactionStatus.Completed;

    public static string Describe(int? transactionStatusId) =>
        transactionStatusId switch
        {
            NayaxTransactionStatusIds.Completed => "Approved / Completed",
            NayaxTransactionStatusIds.PendingSettlementNotFinal => "Pending / Settlement not final",
            NayaxTransactionStatusIds.Refunded => "Refunded",
            NayaxTransactionStatusIds.CancelledOrDeclined26 => "Cancelled / declined",
            NayaxTransactionStatusIds.CashlessCancelledProductNotDispensed => "Cashless cancelled - Product could not be dispensed",
            NayaxTransactionStatusIds.CancelledOrDeclined31 => "Cancelled / declined",
            NayaxTransactionStatusIds.PendingBatch => "Pending batch",
            NayaxTransactionStatusIds.CancelledOrDeclined250 => "Cancelled / declined",
            null => "Unknown",
            _ => $"Status {transactionStatusId}"
        };
}
