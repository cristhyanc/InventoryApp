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
///
/// <para><paramref name="PaidTo"/> is the party it is paid to (issue #1421), normalised by
/// <see cref="SiteCommissionParty"/>: the empty string is the site itself. A site may hold several
/// agreements covering one date as long as they are paid to different parties, which is why
/// <see cref="EffectiveFinancialConfiguration.ResolveCoverage"/> answers with every covering
/// agreement rather than one.</para>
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
    decimal? AmountPerTransaction = null,
    string PaidTo = "");

/// <summary>
/// What a site's commission configuration says about one business date (issue #1421).
///
/// <para><see cref="Agreements"/> holds every agreement that covers the date - at most one per party
/// - ordered with the site's own agreement first and the named parties after it by name, so the
/// representative terms a row displays are chosen the same way every time. Commission due for a sale
/// is the sum of what each of them charges.</para>
///
/// <para>The two flags are configuration problems rather than amounts, and they are judged per party:
/// <see cref="HasOverlap"/> when two agreements of one party cover the date (those two charge
/// nothing, as an ambiguous agreement always has), and <see cref="HasConfigurationGap"/> when a party
/// that should be covered is not. Either makes the affected report provisional rather than letting it
/// silently pick one agreement.</para>
/// </summary>
public readonly record struct SiteCommissionCoverage(
    IReadOnlyList<CommissionAgreement> Agreements,
    bool HasConfigurationGap,
    bool HasOverlap)
{
    /// <summary>A site with no agreement at all: a valid zero, with nothing to explain.</summary>
    public static SiteCommissionCoverage None { get; } = new([], false, false);

    /// <summary>
    /// Whether anything about this date's coverage is unresolved, which is what makes a figure
    /// derived from it provisional.
    /// </summary>
    public bool IsIncomplete => HasConfigurationGap || HasOverlap;
}

public readonly record struct EffectiveNayaxFeeRate(DateTime EffectiveFrom, decimal FeeExGst);

public static class EffectiveFinancialConfiguration
{
    /// <summary>
    /// Every agreement of <paramref name="siteId"/> that covers <paramref name="effectiveAt"/>, with
    /// the configuration problems of that date (issue #1421). Both boundary dates are inclusive, and
    /// the date alone decides - a sale's business date, never the raw instant its caller holds.
    ///
    /// <para><strong>Agreements are grouped by party</strong>
    /// (<see cref="SiteCommissionParty.Key"/>). A party with exactly one covering agreement
    /// contributes it. A party with two is an overlap: neither is charged, because picking one
    /// silently is what this rule exists to prevent. A party with none is judged by its own gap
    /// rule.</para>
    ///
    /// <para><strong>The gap rule differs by party, deliberately.</strong> For the site itself an
    /// agreement that exists and does not cover the date is a gap, exactly as it was before this
    /// issue, so every report of a site paid only its own commission reads as it always did. For a
    /// named party only an uncovered date <em>between</em> two of its agreements is a gap: a party
    /// that starts in March was owed nothing in January, and a party whose agreement has ended is
    /// owed nothing after it - neither is a configuration mistake, and neither may make another
    /// party's figures provisional.</para>
    /// </summary>
    public static SiteCommissionCoverage ResolveCoverage(
        IEnumerable<CommissionAgreement> agreements,
        long siteId,
        DateTime effectiveAt)
    {
        ArgumentNullException.ThrowIfNull(agreements);

        var date = effectiveAt.Date;
        var covering = new List<CommissionAgreement>();
        var hasGap = false;
        var hasOverlap = false;

        foreach (var party in agreements
            .Where(agreement => agreement.SiteId == siteId)
            .GroupBy(agreement => SiteCommissionParty.Key(agreement.PaidTo))
            .OrderBy(party => party.Key.Length == 0 ? 0 : 1)
            .ThenBy(party => party.Key, StringComparer.Ordinal))
        {
            var matches = party
                .Where(agreement => agreement.EffectiveFrom.Date <= date &&
                    (!agreement.EffectiveTo.HasValue || agreement.EffectiveTo.Value.Date >= date))
                .OrderBy(agreement => agreement.EffectiveFrom)
                .ToList();

            if (matches.Count > 1)
            {
                hasOverlap = true;
                continue;
            }

            if (matches.Count == 1)
            {
                covering.Add(matches[0]);
                continue;
            }

            hasGap |= party.Key.Length == 0 ||
                (party.Any(agreement => agreement.EffectiveTo.HasValue && agreement.EffectiveTo.Value.Date < date) &&
                 party.Any(agreement => agreement.EffectiveFrom.Date > date));
        }

        return new SiteCommissionCoverage(covering, hasGap, hasOverlap);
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
/// sale is charged (<see cref="ChargesTransaction(CommissionAgreement, decimal)"/>), and nothing otherwise, so a period's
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

    /// <summary>
    /// <strong>Commission due for one completed sale</strong> (issue #1421): the sum of what every
    /// agreement covering it charges, which is one amount for a site paid only its own commission and
    /// the total of the parties for a site that owes several. An empty set is a valid zero.
    /// </summary>
    public static decimal CommissionAmount(
        IEnumerable<CommissionAgreement> agreements, decimal sale, NayaxPaymentType paymentType)
    {
        ArgumentNullException.ThrowIfNull(agreements);
        return agreements.Sum(agreement => CommissionAmount(agreement, sale, paymentType));
    }

    /// <summary>
    /// Whether this completed sale is charged a per-transaction amount by any covering agreement
    /// (issue #1421). It answers once for the sale, however many agreements charge it: a sale is one
    /// transaction whatever a site owes for it.
    /// </summary>
    public static bool ChargesTransaction(IEnumerable<CommissionAgreement> agreements, decimal sale)
    {
        ArgumentNullException.ThrowIfNull(agreements);
        return agreements.Any(agreement => ChargesTransaction(agreement, sale));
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
