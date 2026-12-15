using Inventory.Domain.Tenancy;

namespace Inventory.Application.Machines.FeedbackLinks;

/// <summary>The state of one machine's feedback link, as a signed-in operator sees it (issue #1411).</summary>
public enum MachineFeedbackLinkState
{
    /// <summary>The machine has never had a link, so customers have nothing to scan.</summary>
    None,

    /// <summary>The link is on.</summary>
    Enabled,

    /// <summary>The link exists but is off; turning it on again revives the printed sticker.</summary>
    Disabled,
}

/// <summary>
/// One machine's current feedback link. <see cref="Token"/>, <see cref="Revision"/> and the instants
/// are <c>null</c> while <see cref="State"/> is <see cref="MachineFeedbackLinkState.None"/>.
/// </summary>
/// <param name="MachineId">The machine.</param>
/// <param name="MachineIsActive">Whether the machine is active; an inactive machine's link is never usable.</param>
/// <param name="State">Whether the machine has a link, and whether it is on.</param>
/// <param name="Token">The current token, shown again so a sticker can be reprinted.</param>
/// <param name="PublicLabel">The label customers see.</param>
/// <param name="Revision">The revision a write must present.</param>
/// <param name="IsUsable">Whether a customer could use the link now: it is on and the machine is active.</param>
/// <param name="CreatedAtUtc">When the current token was issued (first enable or the rotation that issued it).</param>
/// <param name="RotatedAtUtc">When a rotation issued the current token; <c>null</c> if it is the machine's first.</param>
/// <param name="DisabledAtUtc">
/// When the link was last turned off; kept after it is turned on again, relabelled or rotated.
/// </param>
/// <param name="ChangedAtUtc">When the link last changed, by any transition.</param>
public sealed record MachineFeedbackLinkView(
    long MachineId,
    bool MachineIsActive,
    MachineFeedbackLinkState State,
    string? Token,
    string? PublicLabel,
    int? Revision,
    bool IsUsable,
    DateTime? CreatedAtUtc,
    DateTime? RotatedAtUtc,
    DateTime? DisabledAtUtc,
    DateTime? ChangedAtUtc);

public enum MachineFeedbackLinkWriteOutcome
{
    Succeeded,

    /// <summary>No machine of the caller's business has that id.</summary>
    NotFound,

    /// <summary>The request cannot be applied (a validation or state refusal, with its sentence).</summary>
    Refused,

    /// <summary>The presented revision is not the current one; nothing was written.</summary>
    Conflict,
}

public sealed record MachineFeedbackLinkWriteAttempt(
    MachineFeedbackLinkWriteOutcome Outcome,
    string? Refusal,
    MachineFeedbackLinkView? Link)
{
    public static MachineFeedbackLinkWriteAttempt Succeeded(MachineFeedbackLinkView link) =>
        new(MachineFeedbackLinkWriteOutcome.Succeeded, null, link);

    public static MachineFeedbackLinkWriteAttempt NotFound() =>
        new(MachineFeedbackLinkWriteOutcome.NotFound, null, null);

    public static MachineFeedbackLinkWriteAttempt Refused(string refusal) =>
        new(MachineFeedbackLinkWriteOutcome.Refused, refusal, null);

    public static MachineFeedbackLinkWriteAttempt Conflict(string refusal, MachineFeedbackLinkView current) =>
        new(MachineFeedbackLinkWriteOutcome.Conflict, refusal, current);
}

/// <summary>Which change a write makes to a machine's link.</summary>
public enum MachineFeedbackLinkChange
{
    /// <summary>Turn the link on (creating it the first time) and set its public label.</summary>
    Enabled,

    /// <summary>Turn the link off, keeping its token.</summary>
    Disabled,

    /// <summary>Retire the current token and issue a new one, keeping the label and on/off state.</summary>
    Rotated,
}

/// <summary>Everything one link write needs, decided by the use case before the store is called.</summary>
/// <param name="MachineId">The machine, as the route named it.</param>
/// <param name="Change">What to do.</param>
/// <param name="ExpectedRevision">The revision the caller saw; <c>null</c> means "no link yet".</param>
/// <param name="PublicLabel">The normalised label, for <see cref="MachineFeedbackLinkChange.Enabled"/> only.</param>
/// <param name="NewToken">A freshly generated token, used only when the write creates a link.</param>
/// <param name="Actor">Who is making the change.</param>
/// <param name="AtUtc">When.</param>
public sealed record MachineFeedbackLinkWrite(
    long MachineId,
    MachineFeedbackLinkChange Change,
    int? ExpectedRevision,
    string? PublicLabel,
    string NewToken,
    ActorIdentity Actor,
    DateTime AtUtc);

/// <summary>The narrow persistence port of the feedback links (issue #1411).</summary>
public interface IMachineFeedbackLinkStore
{
    /// <summary>The machine's current link, or <c>null</c> when the caller's business has no such machine.</summary>
    Task<MachineFeedbackLinkView?> GetAsync(long machineId, CancellationToken cancellationToken);

    /// <summary>
    /// Applies one change inside one write-locked transaction: the machine and its current link are
    /// re-read in the lock, the revision compared, and the change written or refused.
    /// </summary>
    Task<MachineFeedbackLinkWriteAttempt> WriteAsync(
        MachineFeedbackLinkWrite write, CancellationToken cancellationToken);
}

/// <summary>One structured audit event per committed link change. Never carries the token or the label.</summary>
public sealed record MachineFeedbackLinkAuditEntry(
    string ActorDirectoryTenantId,
    string ActorObjectId,
    int BusinessId,
    long MachineId,
    MachineFeedbackLinkChange Change,
    int Revision,
    DateTime OccurredAtUtc);

public interface IMachineFeedbackLinkAudit
{
    void Record(MachineFeedbackLinkAuditEntry entry);
}
