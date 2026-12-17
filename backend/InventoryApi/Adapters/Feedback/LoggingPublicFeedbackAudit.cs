using System.Diagnostics;
using Inventory.Application.Feedback.Public;

namespace InventoryApi.Adapters.Feedback;

/// <summary>
/// Writes one structured <see cref="ILogger"/> event per anonymous feedback submission (issue
/// #1425). The entry type has no field for the token, the message, the product name, the selection
/// code, the reply email or the client address, which keeps all of them out of the log structurally
/// rather than by this sink's discretion.
/// </summary>
public sealed class LoggingPublicFeedbackAudit : IPublicFeedbackAudit
{
    private readonly ILogger<LoggingPublicFeedbackAudit> _logger;
    private readonly IHttpContextAccessor _httpContextAccessor;

    public LoggingPublicFeedbackAudit(
        ILogger<LoggingPublicFeedbackAudit> logger,
        IHttpContextAccessor httpContextAccessor)
    {
        _logger = logger;
        _httpContextAccessor = httpContextAccessor;
    }

    public void Record(PublicFeedbackAuditEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);

        _logger.LogInformation(
            "Public feedback submission. Outcome {Outcome}; link {LinkId}; business {BusinessId}; "
                + "category {Category}; occurred {OccurredAtUtc:O}; correlation {CorrelationId}.",
            entry.Outcome,
            entry.LinkId,
            entry.BusinessId,
            entry.Category,
            entry.OccurredAtUtc,
            CorrelationId());
    }

    private string CorrelationId() =>
        Activity.Current?.Id
            ?? _httpContextAccessor.HttpContext?.TraceIdentifier
            ?? "unknown";
}
