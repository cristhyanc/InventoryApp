using Inventory.Domain.Feedback;
using Xunit;

namespace Inventory.UnitTests.Domain.Feedback;

/// <summary>The submission rules of anonymous customer feedback (issue #1425).</summary>
public class CustomerFeedbackPolicyTests
{
    private static CustomerFeedbackDraft Draft(
        string? category = "General",
        string? message = "Hello",
        int? rating = null,
        string? selectionCode = null,
        string? replyEmail = null,
        string? productName = null) =>
        new(category, message, rating, selectionCode, replyEmail, productName);

    [Fact]
    public void A_valid_suggestion_is_trimmed_and_kept_as_plain_text()
    {
        var result = CustomerFeedbackPolicy.Validate(Draft(
            "ProductSuggestion", "  <script>x</script>  ", 5, " A1 ", " me@example.com ", " Peanuts "));

        Assert.True(result.IsValid);
        Assert.Equal(
            new ValidCustomerFeedback(CustomerFeedbackCategory.ProductSuggestion, "<script>x</script>", 5, "A1", "me@example.com", "Peanuts"),
            result.Feedback);
    }

    [Theory]
    [InlineData("ProductSuggestion", CustomerFeedbackCategory.ProductSuggestion)]
    [InlineData("Restock", CustomerFeedbackCategory.Restock)]
    [InlineData("MachineFault", CustomerFeedbackCategory.MachineFault)]
    [InlineData("PaymentIssue", CustomerFeedbackCategory.PaymentIssue)]
    [InlineData("General", CustomerFeedbackCategory.General)]
    public void Exactly_the_five_published_category_names_parse(string name, CustomerFeedbackCategory expected)
    {
        Assert.True(CustomerFeedbackPolicy.TryParseCategory(name, out var category));
        Assert.Equal(expected, category);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("general")]
    [InlineData("1")]
    [InlineData("Complaint")]
    public void Anything_else_is_not_a_category(string? name) =>
        Assert.False(CustomerFeedbackPolicy.TryParseCategory(name, out _));

    [Fact]
    public void The_message_is_one_to_a_thousand_characters_after_trimming()
    {
        Assert.True(CustomerFeedbackPolicy.Validate(Draft(message: new string('x', 1000))).IsValid);
        Assert.True(CustomerFeedbackPolicy.Validate(Draft(message: " " + new string('x', 1000) + " ")).IsValid);
        Assert.Equal(CustomerFeedbackPolicy.MessageTooLongRefusal, CustomerFeedbackPolicy.Validate(Draft(message: new string('x', 1001))).Refusal);
        Assert.Equal(CustomerFeedbackPolicy.MessageRequiredRefusal, CustomerFeedbackPolicy.Validate(Draft(message: "  ")).Refusal);
        Assert.Equal(CustomerFeedbackPolicy.MessageRequiredRefusal, CustomerFeedbackPolicy.Validate(Draft(message: null)).Refusal);
    }

    [Theory]
    [InlineData(1, true)]
    [InlineData(5, true)]
    [InlineData(0, false)]
    [InlineData(6, false)]
    [InlineData(-1, false)]
    public void A_rating_is_one_to_five(int rating, bool valid) =>
        Assert.Equal(valid, CustomerFeedbackPolicy.Validate(Draft(rating: rating)).IsValid);

    [Fact]
    public void A_selection_code_is_at_most_twenty_characters_and_blank_means_none()
    {
        Assert.Equal("12345678901234567890", CustomerFeedbackPolicy.Validate(Draft(selectionCode: "12345678901234567890")).Feedback!.SelectionCode);
        Assert.Null(CustomerFeedbackPolicy.Validate(Draft(selectionCode: "   ")).Feedback!.SelectionCode);
        Assert.Equal(CustomerFeedbackPolicy.SelectionCodeRefusal, CustomerFeedbackPolicy.Validate(Draft(selectionCode: new string('1', 21))).Refusal);
    }

    [Theory]
    [InlineData("me@example.com", true)]
    [InlineData("first.last+tag@sub.example.com.au", true)]
    [InlineData("not an email", false)]
    [InlineData("me@", false)]
    [InlineData("me@localhost", false)]
    [InlineData("Sam <sam@example.com>", false)]
    [InlineData("a@example.com, b@example.com", false)]
    public void A_reply_email_is_one_plain_address(string email, bool valid) =>
        Assert.Equal(valid, CustomerFeedbackPolicy.Validate(Draft(replyEmail: email)).IsValid);

    [Fact]
    public void A_reply_email_is_at_most_254_characters()
    {
        var local = new string('a', 64);
        var longest = $"{local}@{new string('b', 63)}.{new string('c', 63)}.{new string('d', 58)}.au";
        Assert.Equal(254, longest.Length);
        Assert.True(CustomerFeedbackPolicy.Validate(Draft(replyEmail: longest)).IsValid);
        Assert.False(CustomerFeedbackPolicy.Validate(Draft(replyEmail: "x" + longest)).IsValid);
    }

    [Fact]
    public void A_product_name_is_required_for_a_suggestion_and_refused_for_anything_else()
    {
        Assert.Equal(CustomerFeedbackPolicy.ProductNameRequiredRefusal, CustomerFeedbackPolicy.Validate(Draft("ProductSuggestion")).Refusal);
        Assert.Equal(CustomerFeedbackPolicy.ProductNameRequiredRefusal, CustomerFeedbackPolicy.Validate(Draft("ProductSuggestion", productName: new string('p', 121))).Refusal);
        Assert.True(CustomerFeedbackPolicy.Validate(Draft("ProductSuggestion", productName: new string('p', 120))).IsValid);
        Assert.Equal(CustomerFeedbackPolicy.ProductNameNotAllowedRefusal, CustomerFeedbackPolicy.Validate(Draft("Restock", productName: "Chips")).Refusal);
        Assert.True(CustomerFeedbackPolicy.Validate(Draft("Restock", productName: "  ")).IsValid);
    }

    [Fact]
    public void No_refusal_repeats_what_the_sender_typed()
    {
        var drafts = new[]
        {
            Draft("SECRET-CATEGORY"),
            Draft(message: new string('S', 1001)),
            Draft(selectionCode: "SECRET-SELECTION-CODE-TOO-LONG"),
            Draft(replyEmail: "SECRET-EMAIL"),
            Draft("Restock", productName: "SECRET-PRODUCT"),
        };

        foreach (var draft in drafts)
        {
            var refusal = CustomerFeedbackPolicy.Validate(draft).Refusal!;
            Assert.DoesNotContain("SECRET", refusal, StringComparison.Ordinal);
            Assert.DoesNotContain("SSSS", refusal, StringComparison.Ordinal);
        }
    }
}
