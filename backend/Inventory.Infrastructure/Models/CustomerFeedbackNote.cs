using System.Text.Json.Serialization;

namespace Inventory.Infrastructure.Models;

/// <summary>
/// One private note an operator wrote beside a piece of customer feedback (issue #1413). It is the
/// business's own record of what was done about the feedback and is never shown to the customer -
/// nothing in this application sends anything to them at all (the repository owner's decision of
/// 17 December 2026).
///
/// <para>Tenant-owned: stamped, filtered and enforced centrally like every other business row, and
/// written only in the caller's own resolved business scope - there is no lease and no
/// filter-ignoring read anywhere on this path, unlike the anonymous submission of issue #1425.</para>
///
/// <para><strong>Append-only.</strong> The inbox adds notes and nothing edits or removes one, which
/// is what makes a colleague's note safe: a note written against a revision somebody else has moved
/// is refused with that colleague's note, never written over it.</para>
/// </summary>
public class CustomerFeedbackNote : IBusinessOwned
{
    public long Id { get; set; }

    [JsonIgnore]
    public int BusinessId { get; set; }

    /// <summary>The <see cref="CustomerFeedbackItem"/> this note is about. Cascades: a note has no meaning without it.</summary>
    public long FeedbackId { get; set; }

    /// <summary>The note itself, as plain text, trimmed, 1-1000 characters.</summary>
    public required string Note { get; set; }

    /// <summary>
    /// The author's membership, identified by the Entra <c>(tid, oid)</c> pair that is this
    /// application's one identity rule (<c>BusinessMembership</c>), exactly as
    /// <see cref="MachineFeedbackLink.ChangedByDirectoryTenantId"/> records who changed a link.
    ///
    /// <para>It is stored and deliberately not published: a member's name and address are guarded by
    /// <c>Members.Manage</c>, and the inbox carries <c>Inventory.Operate</c>.</para>
    /// </summary>
    public required string AuthorDirectoryTenantId { get; set; }

    /// <summary>The author's Entra object id; see <see cref="AuthorDirectoryTenantId"/>.</summary>
    public required string AuthorObjectId { get; set; }

    /// <summary>When the note was written, as a UTC instant.</summary>
    public DateTime CreatedAtUtc { get; set; }
}
