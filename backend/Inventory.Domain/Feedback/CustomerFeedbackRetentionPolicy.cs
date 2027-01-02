namespace Inventory.Domain.Feedback;

/// <summary>
/// Decision D6's reply-email retention rule (issue #1434, fourth child of #1424): a customer's reply
/// address is erased 90 days after the business marked their feedback Resolved, and the rest of the
/// item - category, message, rating, selection code and product name - is kept as the business's own
/// record.
///
/// <para>It is the one place the rule is written, so the scheduled erasure, its persistence adapter
/// and the tests all count from the same instant with the same boundary, exactly as
/// <see cref="CustomerFeedbackInboxPolicy.ResolvedAtFor"/> is the one place that decides what a status
/// change does to the instant it counts <em>from</em>. Nothing here reads a clock, a database or a
/// request: the instant is always passed in.</para>
///
/// <para><b>Only three things make an item due</b>, and all three are about the row rather than about
/// who is asking: it is <see cref="CustomerFeedbackStatus.Resolved"/>, it carries a resolved instant
/// that is at least <see cref="ReplyEmailRetention"/> old, and it still has an address to erase. The
/// last of those is what makes a second sweep over the same item find nothing to do, and the first is
/// why reopening before the 90 days keeps the address - a reopen clears the instant, so there is
/// nothing due - while reopening <em>after</em> the erasure brings nothing back: the column is
/// already <see langword="null"/> and no status change writes one.</para>
/// </summary>
public static class CustomerFeedbackRetentionPolicy
{
    /// <summary>
    /// How long a reply address is kept after the item became Resolved: 90 days, the repository
    /// owner's decision D6 of 14 December 2026, and the promise Privacy Policy section 8 makes.
    /// </summary>
    public static readonly TimeSpan ReplyEmailRetention = TimeSpan.FromDays(90);

    /// <summary>
    /// How many items one erasing statement may cover, so a business holding a long backlog is
    /// erased in bounded steps rather than holding SQLite's single write lock for the whole of it
    /// (docs/architecture.md § SQLite operating assumptions). The caller repeats until a step finds
    /// fewer than this, which is the same shape <c>NayaxSalesHistoryPolicy.BatchRows</c> gives the
    /// background sales import.
    /// </summary>
    public const int EraseBatchRows = 500;

    /// <summary>
    /// The resolved instant at or before which an item's reply address is due to be erased, for a
    /// sweep running at <paramref name="nowUtc"/>. "90 days or more before now" is an inclusive
    /// comparison against this instant: 89 days and 23 hours is still kept, exactly 90 days is
    /// erased.
    /// </summary>
    public static DateTime ReplyEmailCutoffUtc(DateTime nowUtc) => nowUtc - ReplyEmailRetention;

    /// <summary>
    /// Whether one item's reply address is due to be erased at <paramref name="nowUtc"/>. The
    /// erasing statement expresses the same three conditions in SQL; this is what a test, a reader
    /// and that statement are all checked against.
    /// </summary>
    public static bool IsReplyEmailDue(
        CustomerFeedbackStatus status, DateTime? resolvedAtUtc, string? replyEmail, DateTime nowUtc) =>
        status == CustomerFeedbackStatus.Resolved
        && replyEmail is not null
        && resolvedAtUtc is { } resolved
        && resolved <= ReplyEmailCutoffUtc(nowUtc);
}
