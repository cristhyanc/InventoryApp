using Inventory.Domain.Exceptions;
using Inventory.Domain.FinancialConfiguration;
using Xunit;

namespace InventoryApi.Tests.Domain.FinancialConfiguration;

/// <summary>
/// Issue #1420: a site commission agreement charged as a fixed amount per completed transaction,
/// alongside the percentage agreements that existed before it. The calculator is the one formula
/// both kinds go through; the terms policy is the one rule a new agreement's terms are checked by.
/// </summary>
public class PerTransactionCommissionTests
{
    private static CommissionAgreement PerTransaction(
        decimal amount, DateTime? from = null, DateTime? to = null, int id = 1) =>
        new(id, 7, from ?? new DateTime(2026, 1, 1), to, null, CommissionFrequency.Monthly, null, null,
            default, default, CommissionType.PerTransaction, amount);

    private static CommissionAgreement Percentage(
        decimal rate, CommissionBasis basis = CommissionBasis.GrossSales, DateTime? from = null, DateTime? to = null, int id = 1) =>
        new(id, 7, from ?? new DateTime(2026, 1, 1), to, rate, CommissionFrequency.Monthly, basis, null,
            default, default);

    private static decimal Total(CommissionAgreement agreement, IEnumerable<(decimal Sale, NayaxPaymentType Type)> sales) =>
        sales.Sum(sale => SiteCommissionCalculator.CommissionAmount(agreement, sale.Sale, sale.Type));

    [Fact]
    public void An_agreement_with_no_type_is_a_percentage_agreement()
    {
        var agreement = new CommissionAgreement(1, 7, new DateTime(2026, 1, 1), null, .10m,
            CommissionFrequency.Monthly, CommissionBasis.GrossSales, null, default, default);

        Assert.Equal(CommissionType.Percentage, agreement.CommissionType);
        Assert.Null(agreement.AmountPerTransaction);
        Assert.Equal(0, (int)CommissionType.Percentage);
    }

    [Fact]
    public void One_hundred_completed_sales_at_thirty_cents_owe_thirty_dollars()
    {
        var sales = Enumerable.Repeat((2.50m, NayaxPaymentType.Card), 100);

        Assert.Equal(30.00m, Total(PerTransaction(.30m), sales));
    }

    [Fact]
    public void Card_and_cash_sales_are_charged_alike()
    {
        var sales = Enumerable.Repeat((3m, NayaxPaymentType.Card), 80)
            .Concat(Enumerable.Repeat((3m, NayaxPaymentType.Cash), 20));

        Assert.Equal(30.00m, Total(PerTransaction(.30m), sales));
    }

    [Fact]
    public void A_sale_of_unknown_payment_type_is_still_one_transaction()
    {
        Assert.Equal(.30m, SiteCommissionCalculator.CommissionAmount(PerTransaction(.30m), 4m, NayaxPaymentType.Unknown));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void A_zero_value_sale_is_not_charged(decimal sale)
    {
        var agreement = PerTransaction(.30m);

        Assert.False(SiteCommissionCalculator.ChargesTransaction(agreement, sale));
        Assert.Equal(0m, SiteCommissionCalculator.CommissionAmount(agreement, sale, NayaxPaymentType.Card));
        Assert.Equal(0m, SiteCommissionCalculator.EligibleSales(agreement, sale, NayaxPaymentType.Card));
    }

    [Fact]
    public void A_per_transaction_agreement_measures_eligible_sales_as_the_whole_charged_sale()
    {
        var agreement = PerTransaction(.30m);

        Assert.True(SiteCommissionCalculator.ChargesTransaction(agreement, 2.20m));
        Assert.Equal(2.20m, SiteCommissionCalculator.EligibleSales(agreement, 2.20m, NayaxPaymentType.Cash));
    }

    [Fact]
    public void A_percentage_agreement_never_charges_a_transaction_and_is_unchanged()
    {
        var agreement = Percentage(.10m);

        Assert.False(SiteCommissionCalculator.ChargesTransaction(agreement, 10m));
        // An existing 10% agreement on $1,000 of gross sales still owes $100.
        Assert.Equal(100m, Total(agreement, Enumerable.Repeat((10m, NayaxPaymentType.Card), 100)));
        Assert.Equal(1m, SiteCommissionCalculator.CommissionAmount(Percentage(.10m, CommissionBasis.SalesExGst), 11m, NayaxPaymentType.Card));
        Assert.Equal(0m, SiteCommissionCalculator.CommissionAmount(Percentage(.10m, CommissionBasis.CardSales), 11m, NayaxPaymentType.Cash));
    }

    [Fact]
    public void Switching_from_percentage_to_per_transaction_follows_the_business_date()
    {
        var agreements = new[]
        {
            Percentage(.10m, from: new DateTime(2026, 1, 1), to: new DateTime(2026, 12, 31), id: 1),
            PerTransaction(.20m, from: new DateTime(2027, 1, 1), id: 2),
        };

        var december = EffectiveFinancialConfiguration.ResolveCoverage(agreements, 7, new DateTime(2026, 12, 31)).Agreements.Single();
        var january = EffectiveFinancialConfiguration.ResolveCoverage(agreements, 7, new DateTime(2027, 1, 1)).Agreements.Single();

        Assert.Equal(.50m, SiteCommissionCalculator.CommissionAmount(december, 5m, NayaxPaymentType.Card));
        Assert.Equal(.20m, SiteCommissionCalculator.CommissionAmount(january, 5m, NayaxPaymentType.Card));
    }

    [Fact]
    public void Fifty_sales_at_twenty_cents_then_fifty_at_thirty_cents_owe_twenty_five_dollars()
    {
        var agreements = new[]
        {
            PerTransaction(.20m, from: new DateTime(2026, 1, 1), to: new DateTime(2026, 1, 15), id: 1),
            PerTransaction(.30m, from: new DateTime(2026, 1, 16), id: 2),
        };
        var saleDates = Enumerable.Repeat(new DateTime(2026, 1, 10), 50)
            .Concat(Enumerable.Repeat(new DateTime(2026, 1, 20), 50));

        var total = saleDates.Sum(date => SiteCommissionCalculator.CommissionAmount(
            EffectiveFinancialConfiguration.ResolveCoverage(agreements, 7, date).Agreements.Single(), 2m, NayaxPaymentType.Card));

        Assert.Equal(25.00m, total);
    }

    [Fact]
    public void No_type_is_read_as_percentage_and_a_missing_basis_as_gross_sales()
    {
        var terms = SiteCommissionAgreementTermsPolicy.Decide(null, .10m, null, null);

        Assert.Equal(new SiteCommissionAgreementTerms(CommissionType.Percentage, .10m, CommissionBasis.GrossSales, null), terms);
    }

    [Fact]
    public void A_percentage_agreement_keeps_its_rate_and_basis()
    {
        var terms = SiteCommissionAgreementTermsPolicy.Decide(CommissionType.Percentage, .12m, CommissionBasis.CardSales, null);

        Assert.Equal(new SiteCommissionAgreementTerms(CommissionType.Percentage, .12m, CommissionBasis.CardSales, null), terms);
    }

    [Theory]
    [InlineData("0.01")]
    [InlineData("0.20")]
    [InlineData("10.00")]
    [InlineData("10")]
    public void A_per_transaction_amount_within_the_limits_is_accepted(string amount)
    {
        var value = decimal.Parse(amount, System.Globalization.CultureInfo.InvariantCulture);

        var terms = SiteCommissionAgreementTermsPolicy.Decide(CommissionType.PerTransaction, null, null, value);

        Assert.Equal(new SiteCommissionAgreementTerms(CommissionType.PerTransaction, null, null, value), terms);
    }

    [Theory]
    [InlineData("0", SiteCommissionAgreementTermsPolicy.AmountOutOfRangeMessage)]
    [InlineData("-0.20", SiteCommissionAgreementTermsPolicy.AmountOutOfRangeMessage)]
    [InlineData("10.01", SiteCommissionAgreementTermsPolicy.AmountOutOfRangeMessage)]
    [InlineData("0.205", SiteCommissionAgreementTermsPolicy.AmountPrecisionMessage)]
    public void A_per_transaction_amount_outside_the_limits_is_refused(string amount, string message)
    {
        var value = decimal.Parse(amount, System.Globalization.CultureInfo.InvariantCulture);

        var refusal = Assert.Throws<DomainValidationException>(() =>
            SiteCommissionAgreementTermsPolicy.Decide(CommissionType.PerTransaction, null, null, value));

        Assert.Equal(message, refusal.Message);
    }

    [Fact]
    public void Terms_that_do_not_belong_to_the_type_are_refused()
    {
        AssertRefused(SiteCommissionAgreementTermsPolicy.PerTransactionRequiresAmountMessage,
            () => SiteCommissionAgreementTermsPolicy.Decide(CommissionType.PerTransaction, null, null, null));
        AssertRefused(SiteCommissionAgreementTermsPolicy.PerTransactionWithRateMessage,
            () => SiteCommissionAgreementTermsPolicy.Decide(CommissionType.PerTransaction, .10m, null, .20m));
        AssertRefused(SiteCommissionAgreementTermsPolicy.PerTransactionWithBasisMessage,
            () => SiteCommissionAgreementTermsPolicy.Decide(CommissionType.PerTransaction, null, CommissionBasis.GrossSales, .20m));
        AssertRefused(SiteCommissionAgreementTermsPolicy.PercentageWithAmountMessage,
            () => SiteCommissionAgreementTermsPolicy.Decide(CommissionType.Percentage, .10m, null, .20m));
        AssertRefused(SiteCommissionAgreementTermsPolicy.PercentageWithAmountMessage,
            () => SiteCommissionAgreementTermsPolicy.Decide(null, .10m, null, .20m));
        AssertRefused(SiteCommissionAgreementTermsPolicy.PercentageRequiresRateMessage,
            () => SiteCommissionAgreementTermsPolicy.Decide(CommissionType.Percentage, null, null, null));
        AssertRefused(SiteCommissionAgreementTermsPolicy.UnknownTypeMessage,
            () => SiteCommissionAgreementTermsPolicy.Decide((CommissionType)9, .10m, null, null));
    }

    private static void AssertRefused(string message, Action decide) =>
        Assert.Equal(message, Assert.Throws<DomainValidationException>(decide).Message);
}
