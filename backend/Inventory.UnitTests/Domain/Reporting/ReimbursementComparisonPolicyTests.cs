using Inventory.Domain.Reporting;
using Xunit;

namespace InventoryApi.Tests.Domain.Reporting;

/// <summary>
/// The one expected-versus-actual reimbursement rule the Daily, Bookkeeping and Reconciliation
/// reports all call (issue #1262). It replaced <c>DashboardReimbursementPolicy</c> and
/// <c>ReconciliationStatusPolicy</c>, and these cases carry their behaviour forward in the one
/// vocabulary.
/// </summary>
public class ReimbursementComparisonPolicyTests
{
    /// <summary>
    /// The issue's fixture: 10 Sep 2026, a $100 card sale, a single-day payout with a $2.50 fee plus
    /// $0.25 GST that paid $97.25. Card sales less fees less GST on fees is exactly what was paid.
    /// </summary>
    [Fact]
    public void Expected_net_is_card_sales_less_fees_less_gst_on_fees_and_the_fixture_reconciles()
    {
        var result = ReimbursementComparisonPolicy.Compare(new ReimbursementComparisonInputs(
            CardSales: 100m, FeesIncludingGst: 2.75m, ActualNetReimbursement: 97.25m));

        Assert.Equal(97.25m, result.ExpectedNetReimbursement);
        Assert.Equal(97.25m, result.ActualNetReimbursement);
        Assert.Equal(0m, result.Difference);
        Assert.True(result.IsReconciled);
        Assert.Equal("Reconciled", result.Status);
    }

    [Fact]
    public void Adjustments_are_deducted_from_the_expectation()
    {
        var result = ReimbursementComparisonPolicy.Compare(new ReimbursementComparisonInputs(
            CardSales: 100m, FeesIncludingGst: 3.3m, ActualNetReimbursement: 96.2m, Adjustments: 0.5m));

        Assert.Equal(96.2m, result.ExpectedNetReimbursement);
        Assert.Equal(0m, result.Difference);
    }

    [Theory]
    [InlineData(97.26, true, "Reconciled")]
    [InlineData(97.24, true, "Reconciled")]
    [InlineData(97.27, false, "Mismatch")]
    [InlineData(97.23, false, "Mismatch")]
    public void Reconciled_only_within_one_cent_inclusive(decimal actual, bool reconciled, string status)
    {
        var result = ReimbursementComparisonPolicy.Compare(new ReimbursementComparisonInputs(
            CardSales: 100m, FeesIncludingGst: 2.75m, ActualNetReimbursement: actual));

        Assert.Equal(reconciled, result.IsReconciled);
        Assert.Equal(status, result.Status);
    }

    /// <summary>Actual less expected: negative when Nayax paid less than expected.</summary>
    [Fact]
    public void Difference_is_actual_less_expected()
    {
        var result = ReimbursementComparisonPolicy.Compare(new ReimbursementComparisonInputs(
            CardSales: 100m, FeesIncludingGst: 5m, ActualNetReimbursement: 90m));

        Assert.Equal(-5m, result.Difference);
        Assert.False(result.IsReconciled);
        Assert.Equal("Mismatch", result.Status);
    }

    /// <summary>
    /// The Daily report's old rule compared card sales with the net payout, so the fixture day was
    /// a $2.75 mismatch there. The shared rule must never do that.
    /// </summary>
    [Fact]
    public void A_net_payout_is_not_compared_with_gross_card_sales()
    {
        var result = ReimbursementComparisonPolicy.Compare(new ReimbursementComparisonInputs(
            CardSales: 100m, FeesIncludingGst: 2.75m, ActualNetReimbursement: 97.25m));

        Assert.NotEqual("Mismatch", result.Status);
        Assert.NotEqual(-2.75m, result.Difference);
    }

    [Fact]
    public void No_actual_and_no_longer_payout_is_pending_with_no_difference()
    {
        var result = ReimbursementComparisonPolicy.Compare(new ReimbursementComparisonInputs(
            CardSales: 100m, FeesIncludingGst: 5.5m, ActualNetReimbursement: null));

        Assert.Equal("Pending", result.Status);
        Assert.False(result.IsReconciled);
        Assert.Null(result.ActualNetReimbursement);
        Assert.Null(result.Difference);
        Assert.Equal(94.5m, result.ExpectedNetReimbursement);
    }

    /// <summary>
    /// A day inside a multi-day payout, or a range that cuts a payout period, with real card sales:
    /// "Period only", no difference, never a mismatch (issue #1262; issue #1253 for ranges).
    /// </summary>
    [Fact]
    public void Covered_only_by_a_longer_payout_is_period_only_with_no_difference_even_with_card_sales()
    {
        var result = ReimbursementComparisonPolicy.Compare(new ReimbursementComparisonInputs(
            CardSales: 50m, FeesIncludingGst: 1.38m, ActualNetReimbursement: null, IsPeriodOnly: true));

        Assert.Equal("Period only", result.Status);
        Assert.NotEqual("Mismatch", result.Status);
        Assert.False(result.IsReconciled);
        Assert.Null(result.Difference);
    }

    /// <summary>A longer payout beside one that settles the scope exactly never changes the comparison.</summary>
    [Fact]
    public void A_longer_payout_beside_an_exact_one_does_not_change_the_comparison()
    {
        var result = ReimbursementComparisonPolicy.Compare(new ReimbursementComparisonInputs(
            CardSales: 100m, FeesIncludingGst: 5m, ActualNetReimbursement: 95m, IsPeriodOnly: true));

        Assert.Equal("Reconciled", result.Status);
        Assert.Equal(0m, result.Difference);
    }

    /// <summary>A payout of zero is a measured zero and is compared, unlike an absent one.</summary>
    [Fact]
    public void An_actual_of_zero_is_compared_and_is_not_the_absent_case()
    {
        var result = ReimbursementComparisonPolicy.Compare(new ReimbursementComparisonInputs(
            CardSales: 0m, FeesIncludingGst: 0m, ActualNetReimbursement: 0m));

        Assert.Equal("Reconciled", result.Status);
        Assert.Equal(0m, result.ActualNetReimbursement);
        Assert.Equal(0m, result.Difference);
    }

    [Fact]
    public void Provisional_figures_turn_a_match_into_a_warning_but_never_hide_a_mismatch()
    {
        var match = ReimbursementComparisonPolicy.Compare(new ReimbursementComparisonInputs(
            CardSales: 100m, FeesIncludingGst: 2.75m, ActualNetReimbursement: 97.25m, Warning: true));
        var mismatch = ReimbursementComparisonPolicy.Compare(new ReimbursementComparisonInputs(
            CardSales: 100m, FeesIncludingGst: 2.75m, ActualNetReimbursement: 90m, Warning: true));

        Assert.Equal("Warning", match.Status);
        Assert.True(match.IsReconciled);
        Assert.Equal("Mismatch", mismatch.Status);
    }

    [Fact]
    public void Gross_status_uses_the_same_tolerance_and_vocabulary()
    {
        Assert.Equal("Reconciled", ReimbursementComparisonPolicy.GrossStatus(hasImported: true, grossDifference: 0.01m, warning: false));
        Assert.Equal("Mismatch", ReimbursementComparisonPolicy.GrossStatus(hasImported: true, grossDifference: 5m, warning: false));
        Assert.Equal("Warning", ReimbursementComparisonPolicy.GrossStatus(hasImported: true, grossDifference: 0m, warning: true));
        Assert.Equal("Pending", ReimbursementComparisonPolicy.GrossStatus(hasImported: false, grossDifference: 999m, warning: true));
    }

    [Theory]
    [InlineData(0.01, 0.01, true)]
    [InlineData(-0.01, 0.01, true)]
    [InlineData(0.02, 0.01, false)]
    [InlineData(-0.02, 0.01, false)]
    [InlineData(0, 0.01, true)]
    public void Tolerance_is_on_the_absolute_difference(decimal difference, decimal tolerance, bool expected)
    {
        Assert.Equal(expected, ReimbursementComparisonPolicy.IsWithinTolerance(difference, tolerance));
    }

    [Theory]
    [InlineData("Reconciled", "Mismatch", "Mismatch")]
    [InlineData("Pending", "Warning", "Pending")]
    [InlineData("Warning", "Reconciled", "Warning")]
    [InlineData("Period only", "Reconciled", "Period only")]
    [InlineData("Not comparable", "Reconciled", "Not comparable")]
    [InlineData("Warning", "Not comparable", "Not comparable")]
    [InlineData("Not comparable", "Mismatch", "Mismatch")]
    [InlineData("Reconciled", "Reconciled", "Reconciled")]
    public void Combine_reports_the_most_serious_status(string first, string second, string expected)
    {
        Assert.Equal(expected, ReimbursementComparisonPolicy.Combine(first, second));
    }

    /// <summary>
    /// Review of PR #1405: a payout settles the scope's period, but its net Total is not allocated
    /// to the scope (a selected machine). There is no measured actual, so no difference is
    /// computed and the status is never a mismatch, whatever the card sales.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void An_unallocated_payout_is_not_comparable_with_no_difference(bool warning)
    {
        var result = ReimbursementComparisonPolicy.Compare(new ReimbursementComparisonInputs(
            CardSales: 100m, FeesIncludingGst: 2.75m, ActualNetReimbursement: null,
            Warning: warning, IsActualNotAllocated: true));

        Assert.Equal(97.25m, result.ExpectedNetReimbursement);
        Assert.Null(result.ActualNetReimbursement);
        Assert.Null(result.Difference);
        Assert.False(result.IsReconciled);
        Assert.Equal("Not comparable", result.Status);
        Assert.Equal(ReimbursementComparisonPolicy.NotComparableStatus, result.Status);
    }
}
