using System.Text.Json.Serialization;

namespace InventoryApi.DTOs;

/// <summary>
/// The body of <c>POST api/public/feedback/lookup</c> (issue #1425). The token travels in the body,
/// never the path or query, so no request log records it. Any other field is refused.
/// </summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record PublicFeedbackLookupRequest(string? Token);

/// <summary>The answer to a lookup: the link's public label and nothing else.</summary>
public sealed record PublicFeedbackLookupResponse(string PublicLabel);

/// <summary>
/// The body of <c>POST api/public/feedback/submissions</c> (issue #1425). Any field not listed here
/// is refused; there are no payment fields. <see cref="Website"/> is the honeypot: the public form
/// hides it from people, so anything in it was filled in by a script.
/// </summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record PublicFeedbackSubmissionRequest(
    string? Token,
    Guid? ClientRequestId,
    string? Category,
    string? Message,
    int? Rating,
    string? SelectionCode,
    string? ReplyEmail,
    string? ProductName,
    string? Website);

/// <summary>
/// The answer to an accepted submission: the same fixed body whether it was stored now, stored by an
/// earlier attempt with the same request id, or dropped by the honeypot.
/// </summary>
public sealed record PublicFeedbackSubmissionResponse(string Status)
{
    public static PublicFeedbackSubmissionResponse Received { get; } = new("received");
}

/// <summary>The one body every unavailable feedback link is answered with, whatever the reason.</summary>
public sealed record PublicFeedbackUnavailableResponse(string Message)
{
    public static PublicFeedbackUnavailableResponse Instance { get; } =
        new(Controllers.PublicFeedbackController.UnavailableMessage);
}
