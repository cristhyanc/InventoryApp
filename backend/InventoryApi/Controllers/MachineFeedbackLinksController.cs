using Inventory.Application.Access;
using Inventory.Application.Machines.FeedbackLinks;
using InventoryApi.Auth;
using InventoryApi.DTOs;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Identity.Web.Resource;

namespace InventoryApi.Controllers;

/// <summary>
/// A machine's customer feedback link (issue #1411, first child of #1424): read it, turn it on with
/// the label customers see, turn it off, or replace its token. It hangs off the local machine
/// resource, which works for every business with or without a sales provider, and is behind the
/// same <c>Inventory.Operate</c> capability (the repository owner's decision D3 of 14 December
/// 2026). A read-only support session and a role preview may read it; every write is refused by the
/// central method rules, with nothing per action. Nothing here is anonymous: the customer-facing
/// endpoints are issue #1425's.
/// </summary>
[ApiController]
[Route("api/local-machines/{machineId:long}/feedback-link")]
[Authorize]
[RequiredScope("access_as_user")]
[RequireCapability(Capability.InventoryOperate)]
public class MachineFeedbackLinksController : ControllerBase
{
    private const string RefusedTitle = "The feedback link could not be changed.";
    private const string ConflictTitle = "The feedback link was changed by someone else.";

    private readonly GetMachineFeedbackLink _getLink;
    private readonly ChangeMachineFeedbackLink _changeLink;

    public MachineFeedbackLinksController(GetMachineFeedbackLink getLink, ChangeMachineFeedbackLink changeLink)
    {
        _getLink = getLink;
        _changeLink = changeLink;
    }

    /// <summary>The machine's current link; <c>State</c> is <c>None</c> when it has never had one.</summary>
    [HttpGet]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<MachineFeedbackLinkResponse>> Get(long machineId, CancellationToken cancellationToken)
    {
        var link = await _getLink.Handle(machineId, cancellationToken);
        return link is null ? NotFound() : Ok(ToResponse(link));
    }

    /// <summary>Turns the link on (creating it the first time) and sets the label customers see.</summary>
    [HttpPut]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<MachineFeedbackLinkResponse>> Enable(
        long machineId, MachineFeedbackLinkEnableRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return Result(await _changeLink.Enable(
            machineId, request.PublicLabel, request.ExpectedRevision, cancellationToken));
    }

    /// <summary>Turns the link off. Its token is kept, so turning it on again revives the printed sticker.</summary>
    [HttpPost("disable")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<MachineFeedbackLinkResponse>> Disable(
        long machineId, MachineFeedbackLinkRevisionRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return Result(await _changeLink.Disable(machineId, request.ExpectedRevision, cancellationToken));
    }

    /// <summary>Replaces the token: every printed sticker of this machine stops working.</summary>
    [HttpPost("rotate")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<MachineFeedbackLinkResponse>> Rotate(
        long machineId, MachineFeedbackLinkRevisionRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return Result(await _changeLink.Rotate(machineId, request.ExpectedRevision, cancellationToken));
    }

    private ActionResult<MachineFeedbackLinkResponse> Result(MachineFeedbackLinkWriteAttempt attempt) =>
        attempt.Outcome switch
        {
            MachineFeedbackLinkWriteOutcome.Succeeded => Ok(ToResponse(attempt.Link!)),
            MachineFeedbackLinkWriteOutcome.NotFound => NotFound(),
            MachineFeedbackLinkWriteOutcome.Conflict => Conflict(new ProblemDetails
            {
                Title = ConflictTitle,
                Detail = attempt.Refusal,
                Status = StatusCodes.Status409Conflict,
                Extensions = { ["current"] = ToResponse(attempt.Link!) },
            }),
            _ => BadRequest(new ProblemDetails
            {
                Title = RefusedTitle,
                Detail = attempt.Refusal,
                Status = StatusCodes.Status400BadRequest,
            }),
        };

    private static MachineFeedbackLinkResponse ToResponse(MachineFeedbackLinkView link) =>
        new(
            link.MachineId,
            link.MachineIsActive,
            link.State.ToString(),
            link.Token,
            link.Token is null ? null : $"/feedback/{link.Token}",
            link.PublicLabel,
            link.Revision,
            link.IsUsable,
            link.CreatedAtUtc,
            link.RotatedAtUtc,
            link.DisabledAtUtc,
            link.ChangedAtUtc);
}
