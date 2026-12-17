using System.Globalization;
using Inventory.Application.Feedback.Public;
using Inventory.Domain.Feedback;
using InventoryApi.Auth;
using InventoryApi.DTOs;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace InventoryApi.Controllers;

/// <summary>
/// The two anonymous customer feedback routes (issue #1425, child of #1424): a member of the public
/// who scanned a machine's sticker looks up which machine the link is for, and sends feedback about
/// it. Class 6 of the endpoint authorization classes - <c>[AllowAnonymous]</c> with
/// <see cref="PublicFeedbackEndpointAttribute"/>, on these two allowlisted routes only - under the
/// repository owner's decision D1 of 14 December 2026.
///
/// <para>Both are <c>POST</c> with the token in the JSON body, so no request log records it. Every
/// unavailable case (unknown, disabled or retired token; inactive machine; a business that is not
/// <c>Active</c>) is the same <c>404</c> with the same body. No business name, machine name, id or
/// site is ever returned: the lookup answers the link's public label and nothing else, and an
/// accepted submission answers one fixed body.</para>
/// </summary>
[ApiController]
[Route("api/public/feedback")]
[AllowAnonymous]
[PublicFeedbackEndpoint]
public sealed class PublicFeedbackController : ControllerBase
{
    /// <summary>The one body every unavailable link is answered with, whatever the reason.</summary>
    public const string UnavailableMessage = "This feedback link is not available.";

    private readonly PublicFeedback _feedback;

    public PublicFeedbackController(PublicFeedback feedback)
    {
        _feedback = feedback;
    }

    [HttpPost("lookup")]
    public async Task<ActionResult<PublicFeedbackLookupResponse>> Lookup(
        PublicFeedbackLookupRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var label = await _feedback.LookupAsync(request.Token, cancellationToken);

        return label is null
            ? NotFound(Unavailable())
            : Ok(new PublicFeedbackLookupResponse(label));
    }

    [HttpPost("submissions")]
    public async Task<IActionResult> Submit(
        PublicFeedbackSubmissionRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var result = await _feedback.SubmitAsync(
            new PublicFeedbackSubmission(
                request.Token,
                request.ClientRequestId,
                request.Website,
                new CustomerFeedbackDraft(
                    request.Category,
                    request.Message,
                    request.Rating,
                    request.SelectionCode,
                    request.ReplyEmail,
                    request.ProductName),
                ClientAddressKey()),
            cancellationToken);

        switch (result.Outcome)
        {
            case PublicFeedbackSubmissionOutcome.Accepted:
                return Accepted(PublicFeedbackSubmissionResponse.Received);

            case PublicFeedbackSubmissionOutcome.Invalid:
                return BadRequest(new ProblemDetails
                {
                    Status = StatusCodes.Status400BadRequest,
                    Title = "The feedback could not be sent.",
                    Detail = result.Refusal,
                });

            case PublicFeedbackSubmissionOutcome.Throttled:
                var seconds = (int)Math.Ceiling((result.RetryAfter ?? TimeSpan.FromSeconds(1)).TotalSeconds);
                Response.Headers.RetryAfter = seconds.ToString(CultureInfo.InvariantCulture);
                return StatusCode(StatusCodes.Status429TooManyRequests, new ProblemDetails
                {
                    Status = StatusCodes.Status429TooManyRequests,
                    Title = "Too much feedback has been sent from here recently. Please try again later.",
                });

            default:
                return NotFound(Unavailable());
        }
    }

    /// <summary>
    /// The client address the forwarded-headers middleware resolved, as the throttle's key. It is
    /// used for nothing else - never stored, never logged. A request with no address at all shares
    /// one key, which only makes its limit stricter.
    /// </summary>
    private string ClientAddressKey()
    {
        var address = HttpContext.Connection.RemoteIpAddress;
        if (address is null)
        {
            return "unknown";
        }

        return address.IsIPv4MappedToIPv6 ? address.MapToIPv4().ToString() : address.ToString();
    }

    /// <summary>
    /// A plain fixed body rather than a problem document, so nothing per request (a trace id, for
    /// one) can make two unavailable answers differ.
    /// </summary>
    private static PublicFeedbackUnavailableResponse Unavailable() => PublicFeedbackUnavailableResponse.Instance;
}
