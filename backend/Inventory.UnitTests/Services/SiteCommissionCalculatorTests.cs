using Inventory.Domain.FinancialConfiguration;
using Xunit;

namespace InventoryApi.Tests.Services;

public class SiteCommissionCalculatorTests
{
    [Fact]
    public void Gross_sales_commission_uses_full_sale()
    {
        var agreement = Agreement(CommissionBasis.GrossSales, .10m);

        Assert.Equal(1m, SiteCommissionCalculator.CommissionAmount(
            agreement, 10m, NayaxPaymentType.Card));
    }

    [Fact]
    public void Card_sales_commission_excludes_cash()
    {
        var agreement = Agreement(CommissionBasis.CardSales, .10m);

        Assert.Equal(1m, SiteCommissionCalculator.CommissionAmount(
            agreement, 10m, NayaxPaymentType.Card));
        Assert.Equal(0m, SiteCommissionCalculator.CommissionAmount(
            agreement, 10m, NayaxPaymentType.Cash));
    }

    [Fact]
    public void Sales_ex_gst_commission_uses_existing_gst_calculation()
    {
        var agreement = Agreement(CommissionBasis.SalesExGst, .10m);

        Assert.Equal(1m, SiteCommissionCalculator.CommissionAmount(
            agreement, 11m, NayaxPaymentType.Card));
    }

    [Fact]
    public void Effective_agreement_changes_on_boundary_date()
    {
        var agreements = new[]
        {
            Agreement(CommissionBasis.GrossSales, .10m, new DateTime(2026, 1, 1), new DateTime(2026, 6, 30)),
            Agreement(CommissionBasis.GrossSales, .12m, new DateTime(2026, 7, 1))
        };

        Assert.Equal(.10m, Assert.Single(EffectiveFinancialConfiguration.ResolveCoverage(
            agreements, 1, new DateTime(2026, 6, 30)).Agreements).CommissionRate);
        Assert.Equal(.12m, Assert.Single(EffectiveFinancialConfiguration.ResolveCoverage(
            agreements, 1, new DateTime(2026, 7, 1)).Agreements).CommissionRate);
    }

    /// <summary>
    /// Two agreements of one site paid to the same party - here the site itself - still charge
    /// nothing and are reported as an overlap (issue #1421 replaced the exception with the flag
    /// <c>ResolveCoverage</c> answers with, because a site may legitimately hold two agreements for
    /// two parties).
    /// </summary>
    [Fact]
    public void Overlapping_agreements_are_rejected()
    {
        var agreements = new[]
        {
            Agreement(CommissionBasis.GrossSales, .10m, new DateTime(2026, 1, 1)),
            Agreement(CommissionBasis.GrossSales, .12m, new DateTime(2026, 7, 1))
        };

        var coverage = EffectiveFinancialConfiguration.ResolveCoverage(agreements, 1, new DateTime(2026, 7, 1));

        Assert.True(coverage.HasOverlap);
        Assert.Empty(coverage.Agreements);
    }

    private static CommissionAgreement Agreement(
        CommissionBasis basis,
        decimal rate,
        DateTime? from = null,
        DateTime? to = null) =>
        new(
            0,
            1,
            from ?? new DateTime(2026, 1, 1),
            to,
            rate,
            CommissionFrequency.None,
            basis,
            null,
            default,
            default);
}
