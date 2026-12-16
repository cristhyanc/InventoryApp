namespace InventoryApi.DTOs;

/// <summary>
/// Turns a machine's customer feedback link on and sets the label customers see (issue #1411).
/// <c>ExpectedRevision</c> is the revision the caller read, or <c>null</c> when the machine had no
/// link yet.
/// </summary>
public record MachineFeedbackLinkEnableRequest(string? PublicLabel, int? ExpectedRevision);

/// <summary>Turns a link off or replaces its token, presenting the revision the caller read (issue #1411).</summary>
public record MachineFeedbackLinkRevisionRequest(int? ExpectedRevision);

/// <summary>
/// One machine's customer feedback link (issue #1411). <c>State</c> is <c>None</c>, <c>Enabled</c>
/// or <c>Disabled</c>. <c>FeedbackPath</c> is the path of the customer page,
/// <c>/feedback/{token}</c>, which the web application turns into a full link on its own origin
/// exactly as it does for invite links; both it and <c>Token</c> are <c>null</c> while there is no
/// link. <c>IsUsable</c> says whether a customer could send feedback through it now: the link is on
/// and the machine is active. The instants are UTC: <c>CreatedAtUtc</c> is when the current token
/// was issued, <c>RotatedAtUtc</c> is set when a rotation issued it, <c>DisabledAtUtc</c> is when the
/// link was last turned off (kept after it is turned on again, relabelled or rotated) and
/// <c>ChangedAtUtc</c> is the last change of any kind.
/// </summary>
public record MachineFeedbackLinkResponse(
    long MachineId,
    bool MachineIsActive,
    string State,
    string? Token,
    string? FeedbackPath,
    string? PublicLabel,
    int? Revision,
    bool IsUsable,
    DateTime? CreatedAtUtc,
    DateTime? RotatedAtUtc,
    DateTime? DisabledAtUtc,
    DateTime? ChangedAtUtc);
