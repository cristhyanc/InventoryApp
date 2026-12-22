using Inventory.Domain.Feedback;
using Xunit;

namespace InventoryApi.Tests.Domain.Feedback;

/// <summary>
/// The rules of the operator's feedback inbox (issue #1413): the filter vocabularies, the page
/// bounds, which categories are urgent, what a private note may be, and what a status change does to
/// the instant decision D6's retention rule counts from.
/// </summary>
public class CustomerFeedbackInboxPolicyTests
{
    private static readonly DateTime ResolvedAt = new(2026, 12, 21, 4, 15, 0, DateTimeKind.Utc);

    private static readonly DateTime EarlierResolvedAt = new(2026, 12, 18, 1, 0, 0, DateTimeKind.Utc);

    /// <summary>
    /// A status is named by its exact published name. A number, a different case and a name no
    /// status has are each refused, so a stored status is only ever one of the three and a filter
    /// either names one or is refused.
    /// </summary>
    [Theory]
    [InlineData("New", true, CustomerFeedbackStatus.New)]
    [InlineData("InProgress", true, CustomerFeedbackStatus.InProgress)]
    [InlineData("Resolved", true, CustomerFeedbackStatus.Resolved)]
    [InlineData("new", false, (CustomerFeedbackStatus)0)]
    [InlineData("IN_PROGRESS", false, (CustomerFeedbackStatus)0)]
    [InlineData("1", false, (CustomerFeedbackStatus)0)]
    [InlineData("Archived", false, (CustomerFeedbackStatus)0)]
    [InlineData("", false, (CustomerFeedbackStatus)0)]
    [InlineData(null, false, (CustomerFeedbackStatus)0)]
    public void A_status_is_parsed_only_from_its_exact_published_name(
        string? value, bool expected, CustomerFeedbackStatus parsed)
    {
        Assert.Equal(expected, CustomerFeedbackInboxPolicy.TryParseStatus(value, out var status));
        Assert.Equal(parsed, status);
    }

    /// <summary>
    /// The inbox parses a category with exactly the rule a customer's own submission is parsed by,
    /// so "which categories exist" has one answer rather than two that can drift apart.
    /// </summary>
    [Theory]
    [InlineData("MachineFault", true)]
    [InlineData("General", true)]
    [InlineData("machinefault", false)]
    [InlineData("Urgent", false)]
    public void A_category_is_parsed_by_the_submissions_own_rule(string value, bool expected)
    {
        Assert.Equal(expected, CustomerFeedbackInboxPolicy.TryParseCategory(value, out var category));
        Assert.Equal(
            CustomerFeedbackPolicy.TryParseCategory(value, out var submitted),
            CustomerFeedbackInboxPolicy.TryParseCategory(value, out _));
        Assert.Equal(submitted, category);
    }

    /// <summary>
    /// Urgent is the two categories a customer cannot wait on, and nothing else. The list is written
    /// out rather than derived, so a category declared later is not urgent by accident.
    /// </summary>
    [Theory]
    [InlineData(CustomerFeedbackCategory.MachineFault, true)]
    [InlineData(CustomerFeedbackCategory.PaymentIssue, true)]
    [InlineData(CustomerFeedbackCategory.Restock, false)]
    [InlineData(CustomerFeedbackCategory.ProductSuggestion, false)]
    [InlineData(CustomerFeedbackCategory.General, false)]
    public void Urgent_is_a_machine_fault_or_a_payment_issue(CustomerFeedbackCategory category, bool urgent) =>
        Assert.Equal(urgent, CustomerFeedbackInboxPolicy.IsUrgent(category));

    /// <summary>
    /// The page is the server's decision: nothing asked for takes 25, and anything above 100 is
    /// bounded by it rather than refused - a bounded answer is more useful to the page than an
    /// error, and the size actually served is reported back.
    /// </summary>
    [Theory]
    [InlineData(null, null, 1, 25)]
    [InlineData(0, 0, 1, 25)]
    [InlineData(-3, -10, 1, 25)]
    [InlineData(4, 10, 4, 10)]
    [InlineData(2, 100, 2, 100)]
    [InlineData(2, 101, 2, 100)]
    [InlineData(1, 100000, 1, 100)]
    public void A_page_is_bounded_at_twenty_five_by_default_and_a_hundred_at_most(
        int? page, int? pageSize, int expectedPage, int expectedPageSize) =>
        Assert.Equal(
            (expectedPage, expectedPageSize),
            CustomerFeedbackInboxPolicy.ResolvePaging(page, pageSize));

    /// <summary>
    /// The offset a page names is calculated in 64 bits. In 32 bits the last case below wrapped to
    /// an offset of 4 and served the first page's own feedback again under a page number nowhere
    /// near it; an offset past the largest there can be is held there, which names no row, so the
    /// page is honestly empty instead.
    /// </summary>
    [Theory]
    [InlineData(1, 25, 0)]
    [InlineData(2, 25, 25)]
    [InlineData(3, 100, 200)]
    [InlineData(42949674, 100, CustomerFeedbackInboxPolicy.MaxSkip)]
    [InlineData(int.MaxValue, 100, CustomerFeedbackInboxPolicy.MaxSkip)]
    // The largest page whose own offset still fits, so the bound is the exception and not the rule.
    [InlineData(21474837, 100, 2147483600)]
    public void A_page_offset_is_calculated_in_sixty_four_bits(int page, int pageSize, int expectedSkip) =>
        Assert.Equal(expectedSkip, CustomerFeedbackInboxPolicy.ResolveSkip(page, pageSize));

    /// <summary>
    /// An inclusive range ends at the start of the day <em>after</em> its last business day, so that
    /// last day is whole however long it is. The last date a calendar can represent has no day after
    /// it and needs none - nothing can be received later - so that range is open at the top rather
    /// than arithmetic that would overflow before the calendar is ever asked.
    /// </summary>
    [Fact]
    public void The_last_representable_date_leaves_the_range_open_rather_than_overflowing()
    {
        Assert.Equal(
            new DateTime(2026, 12, 22, 0, 0, 0, DateTimeKind.Unspecified),
            CustomerFeedbackInboxPolicy.ExclusiveEndBusinessDate(new DateTime(2026, 12, 21, 13, 45, 0)));
        Assert.Equal(
            DateTime.MaxValue.Date,
            CustomerFeedbackInboxPolicy.ExclusiveEndBusinessDate(DateTime.MaxValue.Date.AddDays(-1)));
        Assert.Null(CustomerFeedbackInboxPolicy.ExclusiveEndBusinessDate(DateTime.MaxValue.Date));
        Assert.Null(CustomerFeedbackInboxPolicy.ExclusiveEndBusinessDate(DateTime.MaxValue));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("\t\n")]
    public void A_blank_note_is_refused(string? note) =>
        Assert.Equal(CustomerFeedbackInboxPolicy.NoteRequiredRefusal, CustomerFeedbackInboxPolicy.ValidateNote(note));

    [Fact]
    public void A_note_of_one_to_a_thousand_characters_is_accepted_and_trimmed()
    {
        Assert.Null(CustomerFeedbackInboxPolicy.ValidateNote("A"));
        Assert.Null(CustomerFeedbackInboxPolicy.ValidateNote(new string('n', 1000)));
        Assert.Equal("Called the site", CustomerFeedbackInboxPolicy.NormalizeNote("  Called the site  "));
    }

    /// <summary>
    /// The length is measured after trimming, so surrounding whitespace neither saves nor sinks a
    /// note that is otherwise exactly at the limit.
    /// </summary>
    [Fact]
    public void A_note_longer_than_a_thousand_characters_is_refused_and_whitespace_is_not_counted()
    {
        Assert.Equal(
            CustomerFeedbackInboxPolicy.NoteTooLongRefusal,
            CustomerFeedbackInboxPolicy.ValidateNote(new string('n', 1001)));
        Assert.Null(CustomerFeedbackInboxPolicy.ValidateNote("  " + new string('n', 1000) + "  "));
    }

    /// <summary>
    /// Resolving records the instant. Reopening - to either of the other two - clears it, so the
    /// reply-email erasure of issue #1434 has nothing due for an item somebody picked back up.
    /// </summary>
    [Theory]
    [InlineData(CustomerFeedbackStatus.New)]
    [InlineData(CustomerFeedbackStatus.InProgress)]
    public void Resolving_records_the_instant_and_reopening_clears_it(CustomerFeedbackStatus reopenedAs)
    {
        Assert.Equal(
            ResolvedAt,
            CustomerFeedbackInboxPolicy.ResolvedAtFor(CustomerFeedbackStatus.Resolved, null, ResolvedAt));
        Assert.Null(CustomerFeedbackInboxPolicy.ResolvedAtFor(reopenedAs, ResolvedAt, ResolvedAt));
    }

    /// <summary>
    /// Confirming a resolution that is already recorded keeps the instant it already carries: the
    /// retention clock counts from when the item was resolved, not from the last time somebody
    /// pressed the button.
    /// </summary>
    [Fact]
    public void Resolving_an_already_resolved_item_keeps_its_original_instant() =>
        Assert.Equal(
            EarlierResolvedAt,
            CustomerFeedbackInboxPolicy.ResolvedAtFor(
                CustomerFeedbackStatus.Resolved, EarlierResolvedAt, ResolvedAt));
}
