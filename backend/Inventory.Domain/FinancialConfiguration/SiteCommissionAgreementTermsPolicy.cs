using Inventory.Domain.Exceptions;

namespace Inventory.Domain.FinancialConfiguration;

/// <summary>
/// The commission terms a new agreement is stored with, after <see cref="SiteCommissionAgreementTermsPolicy"/>
/// accepted them: exactly the fields its <see cref="CommissionType"/> carries, and <see langword="null"/>
/// for the others.
/// </summary>
public readonly record struct SiteCommissionAgreementTerms(
    CommissionType CommissionType,
    decimal? CommissionRate,
    CommissionBasis? Basis,
    decimal? AmountPerTransaction);

/// <summary>
/// The one rule that decides which commission terms a new site commission agreement may carry
/// (issue #1420).
///
/// <list type="bullet">
/// <item>No type is read as <see cref="CommissionType.Percentage"/>, so a client written before the
/// type existed - the current agreement form included - keeps adding exactly the agreement it always
/// added, a missing basis still meaning gross sales.</item>
/// <item>A percentage agreement needs a rate and must not carry an amount per transaction.</item>
/// <item>A per-transaction agreement needs an amount more than $0.00, at most
/// <see cref="MaximumAmountPerTransaction"/> (a typo guard the repository owner confirmed on 15
/// December 2026) and with at most two decimal places, and must carry neither a rate nor a basis.</item>
/// </list>
///
/// <para>Every refusal is a <see cref="DomainValidationException"/> whose sentence is published
/// verbatim as the <c>400</c> body, so it names the field and the limit and nothing about a business,
/// site or other agreement. The rate's own 0-1 range stays where it always was, on the HTTP
/// boundary's existing check.</para>
/// </summary>
public static class SiteCommissionAgreementTermsPolicy
{
    /// <summary>The largest amount per transaction an agreement may carry.</summary>
    public const decimal MaximumAmountPerTransaction = 10.00m;

    public const string UnknownTypeMessage =
        "The commission type must be Percentage or PerTransaction.";

    public const string PercentageRequiresRateMessage =
        "A percentage commission agreement needs a commission rate.";

    public const string PercentageWithAmountMessage =
        "A percentage commission agreement cannot have an amount per transaction.";

    public const string PerTransactionRequiresAmountMessage =
        "A per-transaction commission agreement needs an amount per transaction.";

    public const string PerTransactionWithRateMessage =
        "A per-transaction commission agreement cannot have a commission rate.";

    public const string PerTransactionWithBasisMessage =
        "A per-transaction commission agreement cannot have a commission basis.";

    public const string AmountOutOfRangeMessage =
        "The amount per transaction must be more than $0.00 and no more than $10.00.";

    public const string AmountPrecisionMessage =
        "The amount per transaction can have at most two decimal places.";

    /// <summary>
    /// The terms to store for the submitted values, or a <see cref="DomainValidationException"/>
    /// carrying the first rule they break.
    /// </summary>
    public static SiteCommissionAgreementTerms Decide(
        CommissionType? commissionType,
        decimal? commissionRate,
        CommissionBasis? basis,
        decimal? amountPerTransaction)
    {
        return (commissionType ?? CommissionType.Percentage) switch
        {
            CommissionType.Percentage => PercentageTerms(commissionRate, basis, amountPerTransaction),
            CommissionType.PerTransaction => PerTransactionTerms(commissionRate, basis, amountPerTransaction),
            _ => throw new DomainValidationException(UnknownTypeMessage),
        };
    }

    private static SiteCommissionAgreementTerms PercentageTerms(
        decimal? commissionRate, CommissionBasis? basis, decimal? amountPerTransaction)
    {
        if (!commissionRate.HasValue)
            throw new DomainValidationException(PercentageRequiresRateMessage);
        if (amountPerTransaction.HasValue)
            throw new DomainValidationException(PercentageWithAmountMessage);
        return new SiteCommissionAgreementTerms(
            CommissionType.Percentage, commissionRate, basis ?? CommissionBasis.GrossSales, null);
    }

    private static SiteCommissionAgreementTerms PerTransactionTerms(
        decimal? commissionRate, CommissionBasis? basis, decimal? amountPerTransaction)
    {
        if (commissionRate.HasValue)
            throw new DomainValidationException(PerTransactionWithRateMessage);
        if (basis.HasValue)
            throw new DomainValidationException(PerTransactionWithBasisMessage);
        if (!amountPerTransaction.HasValue)
            throw new DomainValidationException(PerTransactionRequiresAmountMessage);
        var amount = amountPerTransaction.Value;
        if (amount <= 0m || amount > MaximumAmountPerTransaction)
            throw new DomainValidationException(AmountOutOfRangeMessage);
        if (decimal.Round(amount, 2) != amount)
            throw new DomainValidationException(AmountPrecisionMessage);
        return new SiteCommissionAgreementTerms(CommissionType.PerTransaction, null, null, amount);
    }
}
