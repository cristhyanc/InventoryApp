using Inventory.Domain.Feedback;
using Xunit;

namespace Inventory.UnitTests.Domain.Feedback;

/// <summary>
/// The one rule behind decision D6's reply-email erasure (issue #1434): which feedback's reply
/// address is due to be erased, counted from the instant the item last became Resolved.
///
/// <para>The boundary is the whole of it, so it is asserted from both sides: 89 days and 23 hours
/// after resolving is still within the promise the Privacy Policy makes, and exactly 90 days is the
/// moment it is kept by erasing. A policy that rounded either way would either erase a day early -
/// taking an address the business was still entitled to reply from - or a day late, which is the
/// direction the promise is actually about.</para>
/// </summary>
public class CustomerFeedbackRetentionPolicyTests
{
    /// <summary>
    /// The instant the cases below are evaluated at. Any instant would do - nothing here reads a
    /// clock - and a non-midnight one is deliberate: the rule is 90 days after the resolving
    /// instant, not 90 business dates, so it must not quietly depend on a day boundary.
    /// </summary>
    private static readonly DateTime NowUtc = new(2027, 3, 20, 9, 41, 17, DateTimeKind.Utc);

    [Fact]
    public void The_retention_is_ninety_days()
    {
        Assert.Equal(90, CustomerFeedbackRetentionPolicy.ReplyEmailRetention.TotalDays);
    }

    /// <summary>
    /// The cutoff is exactly 90 days before the instant asked about, and an item is due when it was
    /// resolved at or before it - "90 days or more before now", which is what the issue says.
    /// </summary>
    [Fact]
    public void The_cutoff_is_ninety_days_before_the_instant_it_is_asked_for()
    {
        Assert.Equal(
            NowUtc - CustomerFeedbackRetentionPolicy.ReplyEmailRetention,
            CustomerFeedbackRetentionPolicy.ReplyEmailCutoffUtc(NowUtc));
    }

    [Fact]
    public void An_item_resolved_eighty_nine_days_and_twenty_three_hours_ago_keeps_its_address()
    {
        Assert.False(IsDue(NowUtc - TimeSpan.FromDays(89) - TimeSpan.FromHours(23)));
    }

    [Fact]
    public void An_item_resolved_exactly_ninety_days_ago_is_due()
    {
        Assert.True(IsDue(NowUtc - TimeSpan.FromDays(90)));
    }

    [Fact]
    public void An_item_resolved_longer_ago_than_that_is_due_too()
    {
        Assert.True(IsDue(NowUtc - TimeSpan.FromDays(400)));
    }

    /// <summary>
    /// A reopened item has no resolved instant at all (<c>CustomerFeedbackInboxPolicy.ResolvedAtFor</c>
    /// clears it), so there is nothing due however long ago it was resolved before that.
    /// </summary>
    [Theory]
    [InlineData(CustomerFeedbackStatus.New)]
    [InlineData(CustomerFeedbackStatus.InProgress)]
    public void A_reopened_item_has_nothing_due(CustomerFeedbackStatus status)
    {
        Assert.False(
            CustomerFeedbackRetentionPolicy.IsReplyEmailDue(
                status, resolvedAtUtc: null, replyEmail: "someone@example.com", NowUtc));
    }

    /// <summary>
    /// And neither does an item that somehow still carries a resolved instant while not being
    /// resolved: the status is what the rule is about, so a stale instant cannot erase anything.
    /// </summary>
    [Theory]
    [InlineData(CustomerFeedbackStatus.New)]
    [InlineData(CustomerFeedbackStatus.InProgress)]
    public void An_unresolved_item_carrying_an_old_instant_is_still_not_due(CustomerFeedbackStatus status)
    {
        Assert.False(
            CustomerFeedbackRetentionPolicy.IsReplyEmailDue(
                status, NowUtc - TimeSpan.FromDays(400), "someone@example.com", NowUtc));
    }

    /// <summary>
    /// An item that was resolved and has no address is not due: there is nothing to erase, which is
    /// what makes a second sweep over the same item do nothing at all.
    /// </summary>
    [Fact]
    public void An_item_whose_address_is_already_erased_is_not_due()
    {
        Assert.False(
            CustomerFeedbackRetentionPolicy.IsReplyEmailDue(
                CustomerFeedbackStatus.Resolved, NowUtc - TimeSpan.FromDays(400), replyEmail: null, NowUtc));
    }

    /// <summary>An item that was never resolved at all is not due, whatever it carries.</summary>
    [Fact]
    public void An_item_that_was_never_resolved_is_not_due()
    {
        Assert.False(
            CustomerFeedbackRetentionPolicy.IsReplyEmailDue(
                CustomerFeedbackStatus.New, resolvedAtUtc: null, "someone@example.com", NowUtc));
    }

    private static bool IsDue(DateTime resolvedAtUtc) =>
        CustomerFeedbackRetentionPolicy.IsReplyEmailDue(
            CustomerFeedbackStatus.Resolved, resolvedAtUtc, "someone@example.com", NowUtc);
}
