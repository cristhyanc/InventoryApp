using System.Net.Mail;

namespace Inventory.Domain.Feedback;

/// <summary>What a customer's feedback is about (issue #1425). Stored as its number.</summary>
public enum CustomerFeedbackCategory
{
    ProductSuggestion = 1,

    Restock = 2,

    MachineFault = 3,

    PaymentIssue = 4,

    General = 5,
}

/// <summary>
/// Where a feedback item is in the operator's handling of it (issue #1425, completed by issue
/// #1413). Every item is received <see cref="New"/>; the operator inbox of issue #1413 is what moves
/// it on, and <see cref="Resolved"/> carries the instant decision D6's retention rule counts from.
///
/// <para><see cref="InProgress"/> is numbered <c>3</c> rather than slotted between the other two on
/// purpose: the number is what is stored, and renumbering <see cref="Resolved"/> would silently
/// change the meaning of every row already written.</para>
/// </summary>
public enum CustomerFeedbackStatus
{
    New = 1,

    Resolved = 2,

    /// <summary>The operator has picked it up and is working on it (issue #1413).</summary>
    InProgress = 3,
}

/// <summary>
/// One submission as a member of the public sent it, before validation. Every text field is the
/// raw value from the request; <see cref="CustomerFeedbackPolicy.Validate"/> trims and checks it.
/// </summary>
public sealed record CustomerFeedbackDraft(
    string? Category,
    string? Message,
    int? Rating,
    string? SelectionCode,
    string? ReplyEmail,
    string? ProductName);

/// <summary>A submission that passed every rule, trimmed and ready to store as plain text.</summary>
public sealed record ValidCustomerFeedback(
    CustomerFeedbackCategory Category,
    string Message,
    int? Rating,
    string? SelectionCode,
    string? ReplyEmail,
    string? ProductName);

/// <summary>The outcome of <see cref="CustomerFeedbackPolicy.Validate"/>: the valid submission or one refusal.</summary>
public sealed record CustomerFeedbackValidation(ValidCustomerFeedback? Feedback, string? Refusal)
{
    public bool IsValid => Feedback is not null;
}

/// <summary>
/// The rules of a customer's anonymous feedback about one machine (issue #1425, child of #1424):
/// which fields exist, how long each may be, and the abuse limits on the public routes.
///
/// <para>Every refusal is a fixed sentence that repeats nothing the sender typed, so a refusal can
/// be returned and logged without carrying a message, an email address, a product name or a
/// selection code. There are no payment fields at all, so nothing card-shaped can be accepted, and
/// the message is plain text: it is stored exactly as trimmed, never interpreted as markup.</para>
///
/// <para>An optional text field that arrives blank (or as whitespace only) is treated as not given,
/// because that is what an empty form input sends.</para>
/// </summary>
public static class CustomerFeedbackPolicy
{
    public const int MaxMessageLength = 1000;

    public const int MaxSelectionCodeLength = 20;

    public const int MaxReplyEmailLength = 254;

    public const int MaxProductNameLength = 120;

    public const int MinRating = 1;

    public const int MaxRating = 5;

    /// <summary>Submissions one feedback link accepts per rolling hour.</summary>
    public const int SubmissionsPerTokenPerHour = 10;

    /// <summary>Submissions one client address may make per rolling hour, across every link.</summary>
    public const int SubmissionsPerClientPerHour = 30;

    /// <summary>Submissions the whole API instance accepts per rolling hour, across every link and client.</summary>
    public const int SubmissionsPerInstancePerHour = 500;

    /// <summary>The window the three limits above count over.</summary>
    public static readonly TimeSpan ThrottleWindow = TimeSpan.FromHours(1);

    /// <summary>
    /// How long a retry of an accepted submission is recognised without the database while the
    /// limits are spent: the 24 hours the issue promises the original answer for.
    /// </summary>
    public static readonly TimeSpan ReplayWindow = TimeSpan.FromHours(24);

    /// <summary>
    /// The most accepted submissions the replay memory holds: every new row the instance ceiling
    /// admits across one replay window. Every entry is a row in the database and each one needed a free
    /// slot to be recorded, so in normal use it never evicts; the cap (oldest out first) only
    /// guarantees memory stays bounded whatever happens.
    /// </summary>
    public static readonly int ReplayMemoryCapacity =
        SubmissionsPerInstancePerHour * (int)(ReplayWindow / ThrottleWindow);

    public const string CategoryRefusal =
        "Choose what the feedback is about: a product suggestion, restock, machine fault, payment issue or general feedback.";

    public static readonly string MessageRequiredRefusal = "Enter your feedback.";

    public static readonly string MessageTooLongRefusal =
        $"Feedback must be {MaxMessageLength} characters or fewer.";

    public static readonly string RatingRefusal =
        $"A rating must be a whole number of stars from {MinRating} to {MaxRating}.";

    public static readonly string SelectionCodeRefusal =
        $"The selection code must be {MaxSelectionCodeLength} characters or fewer.";

    public static readonly string ReplyEmailRefusal =
        $"Enter a valid email address of {MaxReplyEmailLength} characters or fewer, or leave it empty.";

    public static readonly string ProductNameRequiredRefusal =
        $"Enter the product you would like to see, in {MaxProductNameLength} characters or fewer.";

    public const string ProductNameNotAllowedRefusal =
        "A product name is only sent with a product suggestion.";

    public const string RequestIdRefusal = "The request is missing its request id. Reload the page and try again.";

    /// <summary>
    /// Checks a submission against every rule and returns it trimmed, or the first refusal.
    /// </summary>
    public static CustomerFeedbackValidation Validate(CustomerFeedbackDraft draft)
    {
        ArgumentNullException.ThrowIfNull(draft);

        if (!TryParseCategory(draft.Category, out var category))
            return Refused(CategoryRefusal);

        var message = draft.Message?.Trim();
        if (string.IsNullOrEmpty(message)) return Refused(MessageRequiredRefusal);
        if (message.Length > MaxMessageLength) return Refused(MessageTooLongRefusal);

        if (draft.Rating is { } rating && (rating < MinRating || rating > MaxRating))
            return Refused(RatingRefusal);

        var selectionCode = Optional(draft.SelectionCode);
        if (selectionCode is { Length: > MaxSelectionCodeLength }) return Refused(SelectionCodeRefusal);

        var replyEmail = Optional(draft.ReplyEmail);
        if (replyEmail is not null && !IsValidReplyEmail(replyEmail)) return Refused(ReplyEmailRefusal);

        var productName = Optional(draft.ProductName);
        if (category == CustomerFeedbackCategory.ProductSuggestion)
        {
            if (productName is null || productName.Length > MaxProductNameLength)
                return Refused(ProductNameRequiredRefusal);
        }
        else if (productName is not null)
        {
            return Refused(ProductNameNotAllowedRefusal);
        }

        return new CustomerFeedbackValidation(
            new ValidCustomerFeedback(category, message, draft.Rating, selectionCode, replyEmail, productName),
            null);
    }

    /// <summary>
    /// Whether a value names one of the five categories, by its exact published name. Numbers and
    /// differently cased names are refused, so the stored value is only ever one of the five.
    /// </summary>
    public static bool TryParseCategory(string? value, out CustomerFeedbackCategory category)
    {
        // The categories are numbered from 1, so the default (0) never matches a published name
        // and doubles as "no match".
        category = Enum.GetValues<CustomerFeedbackCategory>()
            .FirstOrDefault(candidate => string.Equals(value, candidate.ToString(), StringComparison.Ordinal));
        return category != default;
    }

    /// <summary>
    /// A single plain address (no display name, no list) of at most
    /// <see cref="MaxReplyEmailLength"/> characters.
    /// </summary>
    private static bool IsValidReplyEmail(string email) =>
        email.Length <= MaxReplyEmailLength
        && MailAddress.TryCreate(email, out var parsed)
        && string.Equals(parsed.Address, email, StringComparison.Ordinal)
        && parsed.Host.Contains('.', StringComparison.Ordinal);

    private static string? Optional(string? value)
    {
        var trimmed = value?.Trim();
        return string.IsNullOrEmpty(trimmed) ? null : trimmed;
    }

    private static CustomerFeedbackValidation Refused(string refusal) => new(null, refusal);
}
