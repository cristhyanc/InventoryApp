using System.Text.Json.Serialization;

namespace Inventory.Infrastructure.Models;

/// <summary>
/// One customer feedback link of one machine (issue #1411). A machine has at most one
/// <em>current</em> link (<see cref="RetiredAtUtc"/> is <c>null</c>); every link a rotation replaced
/// stays as a retired row, holding only its token's hash, so a later lookup can answer a retired
/// token exactly as it answers one that never existed.
///
/// <para>Tenant-owned: stamped, filtered and enforced centrally like every other business row. The
/// machine is referenced by the composite <c>(BusinessId, MachineId)</c> key, so SQLite refuses a
/// link to another business's machine. Deleting the machine deletes its links (cascade): a link is
/// configuration, not history, and a deleted machine's sticker must stop working.</para>
/// </summary>
public class MachineFeedbackLink : IBusinessOwned
{
    public int Id { get; set; }

    [JsonIgnore]
    public int BusinessId { get; set; }

    /// <summary>The local machine (<c>Machines.Id</c>) this link belongs to.</summary>
    public long MachineId { get; set; }

    /// <summary>
    /// The token itself, kept so the operator can show the link again to reprint a sticker;
    /// cleared (<c>null</c>) once the link is retired.
    /// </summary>
    public string? Token { get; set; }

    /// <summary>The token's lower-case hex SHA-256 digest; what a token is looked up by.</summary>
    public required string TokenHash { get; set; }

    /// <summary>The label a customer is shown, entered by the operator. Trimmed, 1-80 characters.</summary>
    public required string PublicLabel { get; set; }

    /// <summary>Whether the link is on. A disabled link keeps its token, so turning it on again revives printed stickers.</summary>
    public bool IsEnabled { get; set; }

    /// <summary>Starts at 1 and increases with every change to the machine's link, across rotations.</summary>
    public int Revision { get; set; }

    public DateTime CreatedAtUtc { get; set; }

    public DateTime ChangedAtUtc { get; set; }

    /// <summary>When a rotation replaced this link; <c>null</c> while it is the machine's current link.</summary>
    public DateTime? RetiredAtUtc { get; set; }

    /// <summary>The Entra tenant of the member who made the last change.</summary>
    public required string ChangedByDirectoryTenantId { get; set; }

    /// <summary>The Entra object id of the member who made the last change.</summary>
    public required string ChangedByObjectId { get; set; }
}
