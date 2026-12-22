using Inventory.Domain.FinancialConfiguration;
using Xunit;

namespace InventoryApi.Tests.Domain.FinancialConfiguration;

/// <summary>
/// Issue #1421: a site may owe commission to more than one party at the same time, so resolution
/// answers with <em>every</em> agreement covering a business date instead of one. Two agreements of
/// the same site and the same Paid to are still an overlap; a gap is judged per party.
/// </summary>
public class MultiPartyCommissionResolutionTests
{
    private const long SiteId = 42;

    private static readonly DateTime March = new(2026, 3, 15);

    [Fact]
    public void Two_agreements_paid_to_different_parties_both_cover_one_date()
    {
        var jnv = PerTransaction(0.10m, new DateTime(2026, 1, 1), null, "JNV Vending");
        var site = PerTransaction(0.20m, new DateTime(2026, 1, 1), null, null);

        var coverage = EffectiveFinancialConfiguration.ResolveCoverage([jnv, site], SiteId, March);

        Assert.Equal([site, jnv], coverage.Agreements);
        Assert.False(coverage.HasConfigurationGap);
        Assert.False(coverage.HasOverlap);
        Assert.Equal(0.30m, coverage.Agreements.Sum(agreement =>
            SiteCommissionCalculator.CommissionAmount(agreement, 4m, NayaxPaymentType.Card)));
    }

    [Fact]
    public void Two_agreements_paid_to_the_same_party_are_still_an_overlap()
    {
        var first = PerTransaction(0.10m, new DateTime(2026, 1, 1), null, "JNV Vending");
        var second = PerTransaction(0.15m, new DateTime(2026, 2, 1), null, " jnv vending ");

        var coverage = EffectiveFinancialConfiguration.ResolveCoverage([first, second], SiteId, March);

        Assert.True(coverage.HasOverlap);
        Assert.Empty(coverage.Agreements);
    }

    /// <summary>
    /// The site's own overlap is the site's own problem: the named party beside it is still charged,
    /// and the site row is still marked provisional by the overlap flag.
    /// </summary>
    [Fact]
    public void One_partys_overlap_leaves_another_partys_agreement_resolved()
    {
        var site = Percentage(0.10m, new DateTime(2026, 1, 1), null, null);
        var siteAgain = Percentage(0.12m, new DateTime(2026, 2, 1), null, "SITE");
        var jnv = PerTransaction(0.10m, new DateTime(2026, 1, 1), null, "JNV Vending");

        var coverage = EffectiveFinancialConfiguration.ResolveCoverage([site, siteAgain, jnv], SiteId, March);

        Assert.True(coverage.HasOverlap);
        Assert.Equal([jnv], coverage.Agreements);
    }

    [Fact]
    public void A_named_party_that_starts_later_leaves_the_earlier_months_a_valid_zero()
    {
        var jnv = PerTransaction(0.10m, new DateTime(2026, 3, 1), null, "JNV Vending");

        var january = EffectiveFinancialConfiguration.ResolveCoverage([jnv], SiteId, new DateTime(2026, 1, 20));

        Assert.Empty(january.Agreements);
        Assert.False(january.HasConfigurationGap);
        Assert.False(january.HasOverlap);
        // A valid zero is nobody's configuration problem, so it names no party either.
        Assert.Empty(january.UnresolvedParties);
    }

    /// <summary>
    /// A gap is recorded against the party whose agreements leave the date uncovered, so a report can
    /// say whose subtotal is partial rather than only that something about the site is unresolved.
    /// </summary>
    [Fact]
    public void A_gap_names_the_party_it_belongs_to()
    {
        var site = Percentage(0.10m, new DateTime(2026, 1, 1), null, null);
        var before = PerTransaction(0.10m, new DateTime(2026, 1, 1), new DateTime(2026, 2, 28), "JNV Vending");
        var after = PerTransaction(0.15m, new DateTime(2026, 4, 1), null, "JNV Vending");

        var coverage = EffectiveFinancialConfiguration.ResolveCoverage([site, before, after], SiteId, March);

        Assert.Equal([site], coverage.Agreements);
        Assert.Equal(
            [new SiteCommissionPartyCoverageProblem("JNV Vending", SiteCommissionCoverageProblem.ConfigurationGap)],
            coverage.UnresolvedParties);
    }

    /// <summary>
    /// An overlap names its party too, under the display name the per-party breakdown uses - "Site"
    /// for the site itself, however the overlapping agreements spelled it.
    /// </summary>
    [Fact]
    public void An_overlap_names_the_party_it_belongs_to()
    {
        var site = Percentage(0.10m, new DateTime(2026, 1, 1), null, null);
        var siteAgain = Percentage(0.12m, new DateTime(2026, 2, 1), null, "SITE");
        var jnv = PerTransaction(0.10m, new DateTime(2026, 1, 1), null, "JNV Vending");

        var coverage = EffectiveFinancialConfiguration.ResolveCoverage([site, siteAgain, jnv], SiteId, March);

        Assert.Equal([jnv], coverage.Agreements);
        Assert.Equal(
            [new SiteCommissionPartyCoverageProblem("Site", SiteCommissionCoverageProblem.Overlap)],
            coverage.UnresolvedParties);
    }

    [Fact]
    public void A_named_party_whose_last_agreement_has_ended_leaves_the_later_months_a_valid_zero()
    {
        var jnv = PerTransaction(0.10m, new DateTime(2026, 1, 1), new DateTime(2026, 2, 28), "JNV Vending");

        var coverage = EffectiveFinancialConfiguration.ResolveCoverage([jnv], SiteId, March);

        Assert.Empty(coverage.Agreements);
        Assert.False(coverage.HasConfigurationGap);
    }

    [Fact]
    public void An_uncovered_date_between_two_agreements_of_one_named_party_is_a_configuration_gap()
    {
        var before = PerTransaction(0.10m, new DateTime(2026, 1, 1), new DateTime(2026, 2, 28), "JNV Vending");
        var after = PerTransaction(0.15m, new DateTime(2026, 4, 1), null, "JNV Vending");

        var coverage = EffectiveFinancialConfiguration.ResolveCoverage([before, after], SiteId, March);

        Assert.True(coverage.HasConfigurationGap);
        Assert.Empty(coverage.Agreements);
    }

    /// <summary>
    /// A gap for one party never makes another party's figures provisional: the site's own
    /// open-ended agreement still resolves while JNV's two agreements leave March uncovered - but the
    /// site row is still told a gap exists.
    /// </summary>
    [Fact]
    public void A_gap_for_one_party_still_resolves_another_partys_agreement()
    {
        var site = Percentage(0.10m, new DateTime(2026, 1, 1), null, null);
        var before = PerTransaction(0.10m, new DateTime(2026, 1, 1), new DateTime(2026, 2, 28), "JNV Vending");
        var after = PerTransaction(0.15m, new DateTime(2026, 4, 1), null, "JNV Vending");

        var coverage = EffectiveFinancialConfiguration.ResolveCoverage([site, before, after], SiteId, March);

        Assert.True(coverage.HasConfigurationGap);
        Assert.Equal([site], coverage.Agreements);
    }

    /// <summary>
    /// The site party's gap rule is unchanged from before issue #1421: an agreement that exists and
    /// does not cover the date is a gap, before its first start and after its last end alike, so
    /// every existing percentage-agreement report reads exactly as it did.
    /// </summary>
    [Theory]
    [InlineData("2026-01-20")]
    [InlineData("2026-07-01")]
    public void The_site_partys_gap_rule_is_unchanged(string date)
    {
        var site = Percentage(0.10m, new DateTime(2026, 3, 1), new DateTime(2026, 6, 30), null);

        var coverage = EffectiveFinancialConfiguration.ResolveCoverage([site], SiteId, DateTime.Parse(date, System.Globalization.CultureInfo.InvariantCulture));

        Assert.True(coverage.HasConfigurationGap);
        Assert.Empty(coverage.Agreements);
    }

    [Fact]
    public void A_site_with_no_agreement_at_all_is_still_a_valid_zero()
    {
        var other = Percentage(0.10m, new DateTime(2026, 1, 1), null, null) with { SiteId = 99 };

        var coverage = EffectiveFinancialConfiguration.ResolveCoverage([other], SiteId, March);

        Assert.Empty(coverage.Agreements);
        Assert.False(coverage.HasConfigurationGap);
        Assert.False(coverage.HasOverlap);
    }

    [Fact]
    public void Resolution_still_includes_both_boundary_dates()
    {
        var first = Percentage(0.10m, new DateTime(2026, 1, 1), new DateTime(2026, 6, 30), null);
        var second = Percentage(0.12m, new DateTime(2026, 7, 1), null, null);

        Assert.Equal(
            [first],
            EffectiveFinancialConfiguration.ResolveCoverage(
                [first, second], SiteId, new DateTime(2026, 6, 30, 23, 59, 0)).Agreements);
        Assert.Equal(
            [second],
            EffectiveFinancialConfiguration.ResolveCoverage(
                [first, second], SiteId, new DateTime(2026, 7, 1)).Agreements);
    }

    /// <summary>
    /// The sum of every covering agreement, which is what commission due for a sale now means:
    /// $0.10 to JNV and $0.20 to the site over 7 completed sales is $2.10, $0.70 and $1.40 by party.
    /// </summary>
    [Fact]
    public void Seven_sales_at_ten_and_twenty_cents_owe_two_dollars_ten_split_by_party()
    {
        var jnv = PerTransaction(0.10m, new DateTime(2026, 1, 1), null, "JNV Vending");
        var site = PerTransaction(0.20m, new DateTime(2026, 1, 1), null, null);
        var coverage = EffectiveFinancialConfiguration.ResolveCoverage([jnv, site], SiteId, March);

        decimal Due(CommissionAgreement agreement) =>
            Enumerable.Repeat(2.50m, 7).Sum(sale =>
                SiteCommissionCalculator.CommissionAmount(agreement, sale, NayaxPaymentType.Card));

        Assert.Equal(0.70m, Due(jnv));
        Assert.Equal(1.40m, Due(site));
        Assert.Equal(2.10m, coverage.Agreements.Sum(Due));
    }

    /// <summary>100 sales of $4.00: the site's 10% of $400 plus JNV's $0.10 each is $50.</summary>
    [Fact]
    public void A_percentage_and_a_per_transaction_party_are_summed()
    {
        var site = Percentage(0.10m, new DateTime(2026, 1, 1), null, null);
        var jnv = PerTransaction(0.10m, new DateTime(2026, 1, 1), null, "JNV Vending");
        var coverage = EffectiveFinancialConfiguration.ResolveCoverage([site, jnv], SiteId, March);

        var due = Enumerable.Repeat(4m, 100).Sum(sale =>
            coverage.Agreements.Sum(agreement =>
                SiteCommissionCalculator.CommissionAmount(agreement, sale, NayaxPaymentType.Card)));

        Assert.Equal(50m, due);
    }

    private static CommissionAgreement PerTransaction(decimal amount, DateTime from, DateTime? to, string? paidTo) =>
        new(0, SiteId, from, to, null, CommissionFrequency.Monthly, null, null, default, default,
            CommissionType.PerTransaction, amount, SiteCommissionParty.Normalize(paidTo));

    private static CommissionAgreement Percentage(decimal rate, DateTime from, DateTime? to, string? paidTo) =>
        new(0, SiteId, from, to, rate, CommissionFrequency.Monthly, CommissionBasis.GrossSales, null, default,
            default, CommissionType.Percentage, null, SiteCommissionParty.Normalize(paidTo));
}
