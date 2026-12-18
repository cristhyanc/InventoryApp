using Inventory.Domain.FinancialConfiguration;

namespace Inventory.Domain.Reporting.Transactions;

/// <summary>
/// Inputs required to derive a single transaction's estimated Nayax fee, site commission, and
/// gross/direct profit. Already-classified facts for one sale; carries no query or persistence
/// behavior.
/// </summary>
public readonly record struct TransactionRowInputs(
    decimal Sale,
    NayaxPaymentType PaymentType,
    NayaxTransactionStatus Status,
    // The sale's business date, which is the only date the effective-dated fee rate and commission
    // agreement below are resolved by (issue #1252). The caller converts the stored UTC instant
    // through the business calendar; this policy never reads a date out of an instant itself.
    DateTime BusinessDate,
    long? SiteId,
    decimal? CostOfGoodsSold,
    // Whether a persisted cost is recorded for this sale (independent of completion status),
    // mirroring Inventory.Infrastructure.Models.SaleCostingStatus.Costed with a non-null CostOfGoodsSold.
    bool HasPersistedCost);

public readonly record struct TransactionRowResult(
    decimal? FeeExGst,
    decimal? FeeGst,
    decimal? FeeIncGst,
    string FeeSource,
    bool FeeUnavailable,
    decimal? CommissionRate,
    CommissionBasis? CommissionBasis,
    decimal? CommissionAmount,
    bool HasOverlappingCommission,
    bool CommissionUnavailable,
    // The covering agreement's type and, for a per-transaction agreement, its amount (issue #1420).
    // Null when no agreement covers the sale. CommissionRate and CommissionBasis are null for a
    // per-transaction agreement, because it has neither.
    //
    // All four single-agreement fields are also null when more than one agreement covers the sale
    // (issue #1421), where HasMultipleCommissionAgreements is true and CommissionAmount is the total
    // of the parties: one rate, basis, type or amount could only describe one of them.
    CommissionType? CommissionType,
    decimal? AmountPerTransaction,
    bool HasMultipleCommissionAgreements,
    // True only when a persisted cost exists AND the sale is completed; gates GrossProfit.
    bool IsCosted,
    decimal? GrossProfit,
    decimal? GrossMarginPercent,
    decimal? DirectProfit,
    decimal? DirectMarginPercent);

/// <summary>
/// Per-transaction row-building policy: the effective-dated Nayax fee-rate lookup and
/// fee-unavailable rule, the effective-dated site commission-agreement lookup and its
/// overlapping/unavailable rules, and the resulting gross/direct profit derivation. Both
/// effective-dated lookups are made on the sale's <em>business</em> date (issue #1252), which the
/// caller resolves through the business calendar before building the inputs. Distinct from
/// (but consistent with) the aggregate bookkeeping/machine-profitability completeness rules in
/// <c>Inventory.Domain.Reporting.Bookkeeping</c>/<c>Profitability</c>: here, each transaction is
/// judged on its own effective-dated coverage rather than period-level completeness.
/// </summary>
public static class TransactionRowPolicy
{
    public static TransactionRowResult Calculate(
        TransactionRowInputs sale,
        IReadOnlyList<EffectiveNayaxFeeRate> rates,
        IReadOnlyList<EffectiveCommissionAgreement> agreements)
    {
        decimal? feeExGst = 0m, feeGst = 0m, feeIncGst = 0m;
        var feeSource = "Not applicable";
        var feeUnavailable = false;
        if (sale.Status == NayaxTransactionStatus.Completed && sale.PaymentType == NayaxPaymentType.Card)
        {
            var rate = EffectiveFinancialConfiguration.ResolveNayaxFeeRate(rates, sale.BusinessDate);
            if (rate is null)
            {
                feeExGst = feeGst = feeIncGst = null;
                feeSource = "Unavailable";
                feeUnavailable = true;
            }
            else
            {
                feeExGst = rate.Value.FeeExGst;
                feeGst = ReportingCalculations.GstFromExcluding(rate.Value.FeeExGst);
                feeIncGst = feeExGst + feeGst;
                feeSource = "Estimated";
            }
        }
        else if (sale.Status == NayaxTransactionStatus.Completed && sale.PaymentType == NayaxPaymentType.Unknown)
        {
            feeExGst = feeGst = feeIncGst = null;
            feeSource = "Unavailable";
            feeUnavailable = true;
        }

        var coverage = SiteCommissionCoverage.None;
        var hasOverlappingCommission = false;
        var commissionUnavailable = false;
        if (sale.Status == NayaxTransactionStatus.Completed && sale.SiteId.HasValue)
        {
            // Every agreement covering the sale's business date, one per party (issue #1421): the
            // row's commission is their total, and a gap or an overlap in any of them leaves this
            // row's commission unavailable rather than understated.
            coverage = EffectiveFinancialConfiguration.ResolveCoverage(
                agreements
                    .Where(x => x.SiteId == sale.SiteId.Value)
                    .Select(item => new CommissionAgreement(
                        0,
                        item.SiteId,
                        item.EffectiveFrom,
                        item.EffectiveTo,
                        item.CommissionRate,
                        CommissionFrequency.None,
                        item.Basis,
                        null,
                        default,
                        default,
                        item.CommissionType,
                        item.AmountPerTransaction,
                        item.PaidTo)),
                sale.SiteId.Value,
                sale.BusinessDate);
            hasOverlappingCommission = coverage.HasOverlap;
            commissionUnavailable = coverage.IsIncomplete;
        }
        else if (sale.Status == NayaxTransactionStatus.Completed)
        {
            commissionUnavailable = true;
        }

        // One agreement is reported exactly as it always was; several report the total and say so,
        // with no single rate, basis, type or amount that could only describe one party.
        var agreement = coverage.Agreements.Count == 1 ? coverage.Agreements[0] : null;
        var hasMultipleAgreements = coverage.Agreements.Count > 1;
        decimal? commissionAmount = commissionUnavailable
            ? null
            : SiteCommissionCalculator.CommissionAmount(coverage.Agreements, sale.Sale, sale.PaymentType);

        var isCosted = sale.HasPersistedCost && sale.Status == NayaxTransactionStatus.Completed;
        decimal? grossProfit = isCosted ? sale.Sale - sale.CostOfGoodsSold!.Value : null;
        decimal? directProfit = grossProfit.HasValue && feeIncGst.HasValue && commissionAmount.HasValue
            ? grossProfit.Value - feeIncGst.Value - commissionAmount.Value
            : null;

        return new TransactionRowResult(
            feeExGst, feeGst, feeIncGst, feeSource, feeUnavailable,
            agreement?.CommissionRate, agreement?.Basis, commissionAmount, hasOverlappingCommission, commissionUnavailable,
            agreement?.CommissionType, agreement?.AmountPerTransaction, hasMultipleAgreements,
            isCosted,
            grossProfit, grossProfit.HasValue ? ReportingCalculations.PercentageOf(grossProfit.Value, sale.Sale) : null,
            directProfit, directProfit.HasValue ? ReportingCalculations.PercentageOf(directProfit.Value, sale.Sale) : null);
    }

}
