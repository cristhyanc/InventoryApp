namespace Inventory.Domain.Feedback;

/// <summary>
/// The rules of the operator's feedback inbox (issue #1413, third child of #1424): which filter
/// values exist, how big a page may be, what counts as urgent, what a private note may contain, and
/// what a status change does to the resolved instant.
///
/// <para>It is the one place those decisions are written, so the list endpoint, the counts endpoint,
/// the detail endpoint and both writes cannot come to disagree - exactly as
/// <see cref="CustomerFeedbackPolicy"/> is the one place the <em>customer's</em> side of the same
/// feature is written. Nothing here reads a clock, a database or a request.</para>
///
/// <para>Every refusal is a fixed sentence that repeats nothing the caller submitted, so a refusal
/// can be returned and logged without carrying a note, a message or a reply address.</para>
/// </summary>
public static class CustomerFeedbackInboxPolicy
{
    /// <summary>The page size used when the caller does not ask for one.</summary>
    public const int DefaultPageSize = 25;

    /// <summary>The largest page the server will serve, whatever the caller asks for.</summary>
    public const int MaxPageSize = 100;

    /// <summary>
    /// The largest number of rows a page may skip. An offset past it names no row at all - a
    /// business's own feedback is counted in an <see cref="int"/>, so there is no row beyond it to
    /// serve - which is what makes <see cref="ResolveSkip"/> able to hold an extreme page there
    /// rather than refuse it.
    /// </summary>
    public const int MaxSkip = int.MaxValue;

    /// <summary>A private note is required and is at least this long once trimmed.</summary>
    public const int MinNoteLength = 1;

    /// <summary>The longest private note the inbox stores, once trimmed.</summary>
    public const int MaxNoteLength = 1000;

    public const string UnknownCategoryRefusal =
        "Filter by one of ProductSuggestion, Restock, MachineFault, PaymentIssue or General.";

    public const string UnknownStatusRefusal = "Filter by one of New, InProgress or Resolved.";

    public const string UnknownMachineRefusal = "Filter by one of this business's own machines.";

    public const string UnknownStatusChangeRefusal = "Set the status to New, InProgress or Resolved.";

    public const string RevisionRequiredRefusal =
        "Send the revision you last read, so a change somebody else made is not overwritten.";

    public const string StaleRevisionRefusal =
        "Somebody else changed this feedback. Read it again and reapply your change.";

    public static readonly string NoteRequiredRefusal = "Enter a note.";

    public static readonly string NoteTooLongRefusal = $"A note must be {MaxNoteLength} characters or fewer.";

    /// <summary>
    /// The categories the inbox and the Dashboard alert treat as urgent: a machine that is not
    /// working and a payment that went wrong are the two a customer cannot wait on. Written out
    /// rather than derived from the enum's order, so a category declared later is not urgent on the
    /// day it is invented.
    /// </summary>
    public static readonly IReadOnlyList<CustomerFeedbackCategory> UrgentCategories =
        [CustomerFeedbackCategory.MachineFault, CustomerFeedbackCategory.PaymentIssue];

    /// <summary>Whether feedback of <paramref name="category"/> is urgent.</summary>
    public static bool IsUrgent(CustomerFeedbackCategory category) => UrgentCategories.Contains(category);

    /// <summary>
    /// The page number and page size the server will actually serve for a requested pair. A missing,
    /// zero or negative value takes the default and anything above <see cref="MaxPageSize"/> is
    /// bounded by it, and the size actually served is reported back to the caller - the same shape
    /// every other bounded listing in this application uses.
    /// </summary>
    public static (int Page, int PageSize) ResolvePaging(int? page, int? pageSize) =>
        (page is > 0 ? page.Value : 1,
            pageSize is > 0 ? Math.Min(pageSize.Value, MaxPageSize) : DefaultPageSize);

    /// <summary>
    /// How many rows a page skips, for a page number and size <see cref="ResolvePaging"/> has
    /// already resolved.
    ///
    /// <para><b>The multiplication is deliberately done in 64 bits.</b> In 32 bits
    /// <c>(page - 1) * pageSize</c> wraps for a large page number: page 42,949,674 at 100 a page
    /// wraps to an offset of 4 and would serve the <em>first</em> page's feedback again under a page
    /// number nowhere near it - the dangerous direction, because the rows look like a legitimate
    /// answer. An offset past <see cref="MaxSkip"/> is held there instead, which names no row, so
    /// such a page is honestly empty while the total the filter matches and the page and size the
    /// caller asked for are still reported back.</para>
    /// </summary>
    public static int ResolveSkip(int page, int pageSize) =>
        (int)Math.Clamp(((long)page - 1) * pageSize, 0, MaxSkip);

    /// <summary>
    /// The business date whose own start is the <em>exclusive</em> upper boundary of a range whose
    /// last included business day is <paramref name="lastBusinessDate"/>: the day after it, so the
    /// last day is whole whether it is 23, 24 or 25 hours long.
    ///
    /// <para><c>null</c> means the range has no upper boundary at all, and the last date a calendar
    /// can represent (9999-12-31) is the one date that answers so: it has no day after it, and needs
    /// none, because nothing can be received after the last representable instant. An open upper
    /// bound is the complete and inclusive answer there, which is what keeps <c>to=9999-12-31</c> an
    /// ordinary listing rather than arithmetic that overflows before the calendar is ever asked.</para>
    /// </summary>
    public static DateTime? ExclusiveEndBusinessDate(DateTime lastBusinessDate) =>
        lastBusinessDate.Date == DateTime.MaxValue.Date ? null : lastBusinessDate.Date.AddDays(1);

    /// <summary>
    /// Whether a value names one of the five categories, by its exact published name. Numbers and
    /// differently cased names are refused, so a filter either names a category or is refused -
    /// never quietly ignored. The same rule <see cref="CustomerFeedbackPolicy.TryParseCategory"/>
    /// applies to a customer's submission.
    /// </summary>
    public static bool TryParseCategory(string? value, out CustomerFeedbackCategory category) =>
        CustomerFeedbackPolicy.TryParseCategory(value, out category);

    /// <summary>
    /// Whether a value names one of the three statuses, by its exact published name, on the same
    /// terms as <see cref="TryParseCategory"/>. The statuses are numbered from 1, so the default
    /// never matches a published name and doubles as "no match".
    /// </summary>
    public static bool TryParseStatus(string? value, out CustomerFeedbackStatus status)
    {
        status = Enum.GetValues<CustomerFeedbackStatus>()
            .FirstOrDefault(candidate => string.Equals(value, candidate.ToString(), StringComparison.Ordinal));
        return status != default;
    }

    /// <summary>
    /// Checks a private note and returns it trimmed, or the one refusal that applies. A note is
    /// stored and returned as plain text: it is trimmed and nothing else is done to it.
    /// </summary>
    public static string? ValidateNote(string? note)
    {
        var trimmed = note?.Trim();
        if (string.IsNullOrEmpty(trimmed) || trimmed.Length < MinNoteLength) return NoteRequiredRefusal;
        return trimmed.Length > MaxNoteLength ? NoteTooLongRefusal : null;
    }

    /// <summary>The note as it is stored. Only call it for a note <see cref="ValidateNote"/> accepted.</summary>
    public static string NormalizeNote(string note)
    {
        ArgumentNullException.ThrowIfNull(note);
        return note.Trim();
    }

    /// <summary>
    /// The resolved instant an item carries after a status change (decision D6's retention clock,
    /// read by the reply-email erasure of issue #1434).
    ///
    /// <list type="bullet">
    ///   <item>Resolving records <paramref name="atUtc"/>.</item>
    ///   <item>Resolving an item that is already resolved keeps the instant it already has, so
    ///   re-confirming a resolution does not restart the retention clock.</item>
    ///   <item>Every other status - reopening a resolved item included - clears it, so a reopened
    ///   item has nothing due.</item>
    /// </list>
    /// </summary>
    public static DateTime? ResolvedAtFor(
        CustomerFeedbackStatus status, DateTime? currentResolvedAtUtc, DateTime atUtc) =>
        status == CustomerFeedbackStatus.Resolved ? currentResolvedAtUtc ?? atUtc : null;
}
