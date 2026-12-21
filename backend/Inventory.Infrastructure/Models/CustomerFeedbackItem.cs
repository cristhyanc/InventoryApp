using System.Text.Json.Serialization;
using Inventory.Domain.Feedback;

namespace Inventory.Infrastructure.Models;

/// <summary>
/// One piece of feedback a member of the public sent about one machine through its feedback link
/// (issue #1425). Tenant-owned: stamped, filtered and enforced centrally like every other business
/// row. It is written only through <c>AppDbContext.BeginCustomerFeedbackWrite</c>, by the anonymous
/// submission route, and the business and machine come from the link row that route read - never
/// from the request.
///
/// <para>The machine is referenced by the composite <c>(BusinessId, MachineId)</c> key and the link
/// by its id, both restricted, so a machine with feedback cannot be deleted (it is deactivated
/// instead, see <c>LocalMachineDeletionReferences</c>) and its links, which a machine delete would
/// cascade, stay as well. No site is stored (decision D2).</para>
///
/// <para>Retention (decision D6): <see cref="ReplyEmail"/> is the one column the 90-day erasure rule
/// applies to, counted from <see cref="ResolvedAtUtc"/>; the rest is kept as the business's own
/// record.</para>
/// </summary>
public class CustomerFeedbackItem : IBusinessOwned
{
    public long Id { get; set; }

    [JsonIgnore]
    public int BusinessId { get; set; }

    /// <summary>The local machine (<c>Machines.Id</c>) the link that received this belongs to.</summary>
    public long MachineId { get; set; }

    /// <summary>The <c>MachineFeedbackLinks</c> row whose token the sender used.</summary>
    public int LinkId { get; set; }

    /// <summary>
    /// The sender's own request id. Unique per link, so a retried submission is answered with the
    /// original result instead of a second row.
    /// </summary>
    public Guid ClientRequestId { get; set; }

    public CustomerFeedbackCategory Category { get; set; }

    /// <summary>The feedback itself, as plain text, trimmed, 1-1000 characters.</summary>
    public required string Message { get; set; }

    /// <summary>Optional star rating, 1-5.</summary>
    public int? Rating { get; set; }

    /// <summary>Optional machine selection code the feedback is about, 1-20 characters.</summary>
    public string? SelectionCode { get; set; }

    /// <summary>The suggested product's name; present only for a product suggestion, 1-120 characters.</summary>
    public string? ProductName { get; set; }

    /// <summary>
    /// Optional address the sender would like a reply at, at most 254 characters. Nothing in the
    /// application sends to it; the operator may reply by hand. Erased 90 days after
    /// <see cref="ResolvedAtUtc"/> (decision D6).
    /// </summary>
    public string? ReplyEmail { get; set; }

    public DateTime ReceivedAtUtc { get; set; }

    public CustomerFeedbackStatus Status { get; set; }

    /// <summary>When the operator marked it resolved; <c>null</c> while it is not. The D6 erasure counts from here.</summary>
    public DateTime? ResolvedAtUtc { get; set; }

    /// <summary>
    /// When the status last changed (issue #1413); <c>null</c> for an item no operator has moved on
    /// yet, which is every item as it arrives.
    /// </summary>
    public DateTime? StatusChangedAtUtc { get; set; }

    /// <summary>
    /// What the operator inbox's writes present and compare (issue #1413). It starts at 1 - the
    /// value the additive migration backfilled every submission with - and increases with every
    /// committed change, a note included, so a note written against a revision somebody else has
    /// since moved is refused rather than losing theirs.
    ///
    /// <para>The anonymous submission route never reads or writes it: a new row simply starts at 1.</para>
    /// </summary>
    public int Revision { get; set; } = 1;
}
