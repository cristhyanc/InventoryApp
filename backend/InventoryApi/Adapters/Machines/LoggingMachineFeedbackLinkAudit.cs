using System.Diagnostics;
using Inventory.Application.Machines.FeedbackLinks;

namespace InventoryApi.Adapters.Machines;

/// <summary>
/// Writes one structured <see cref="ILogger"/> event per committed feedback link change (issue
/// #1411). The entry type has no field for the token or the public label, which keeps both out of
/// the log structurally rather than by this sink's discretion.
/// </summary>
public sealed class LoggingMachineFeedbackLinkAudit : IMachineFeedbackLinkAudit
{
    private readonly ILogger<LoggingMachineFeedbackLinkAudit> _logger;
    private readonly IHttpContextAccessor _httpContextAccessor;

    public LoggingMachineFeedbackLinkAudit(
        ILogger<LoggingMachineFeedbackLinkAudit> logger,
        IHttpContextAccessor httpContextAccessor)
    {
        _logger = logger;
        _httpContextAccessor = httpContextAccessor;
    }

    public void Record(MachineFeedbackLinkAuditEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);

        _logger.LogInformation(
            "Machine feedback link audit. Actor {ActorDirectoryTenantId}/{ActorObjectId}; "
                + "business {BusinessId}; machine {MachineId}; change {Change}; revision {Revision}; "
                + "occurred {OccurredAtUtc:O}; correlation {CorrelationId}.",
            entry.ActorDirectoryTenantId,
            entry.ActorObjectId,
            entry.BusinessId,
            entry.MachineId,
            entry.Change,
            entry.Revision,
            entry.OccurredAtUtc,
            CorrelationId());
    }

    private string CorrelationId() =>
        Activity.Current?.Id
            ?? _httpContextAccessor.HttpContext?.TraceIdentifier
            ?? "unknown";
}
