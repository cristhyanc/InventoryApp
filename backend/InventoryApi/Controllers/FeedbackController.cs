using Inventory.Application.Access;
using Inventory.Application.Feedback.Inbox;
using InventoryApi.Auth;
using InventoryApi.DTOs;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Identity.Web.Resource;

namespace InventoryApi.Controllers;

/// <summary>
/// The operator's customer feedback inbox (issue #1413, third child of #1424): list and filter the
/// feedback customers sent about this business's machines, read one in full, record what was done
/// about it, and keep a private note beside it.
///
/// <para>It is behind the same <c>Inventory.Operate</c> capability as the machine's feedback link
/// (the repository owner's decision D3 of 14 December 2026), with no plan requirement: feedback is
/// on every plan. A read-only support session and a role preview may read the inbox - and are shown
/// no customer reply address and no site, neither of which is read for them - while every write is
/// refused by the central method rules, with nothing per action. The customer-facing routes are
/// issue #1425's and are anonymous; nothing here is.</para>
///
/// <para>Another business's feedback id is a <c>404</c>, like every other business-scoped route: the
/// central tenant query filters, not a predicate written here, are what make it one.</para>
/// </summary>
[ApiController]
[Route("api/feedback")]
[Authorize]
[RequiredScope("access_as_user")]
[RequireCapability(Capability.InventoryOperate)]
public class FeedbackController : ControllerBase
{
    private const string RefusedTitle = "The feedback request could not be answered.";
    private const string ConflictTitle = "This feedback was changed by someone else.";

    private readonly FeedbackInbox _inbox;

    public FeedbackController(FeedbackInbox inbox)
    {
        _inbox = inbox;
    }

    /// <summary>
    /// One page of the business's feedback, newest first. Every filter is optional; an unknown
    /// category, status or machine is a <c>400</c> rather than a silently wider answer.
    /// </summary>
    /// <param name="machineId">One of the business's own machines.</param>
    /// <param name="category">
    /// <c>ProductSuggestion</c>, <c>Restock</c>, <c>MachineFault</c>, <c>PaymentIssue</c> or <c>General</c>.
    /// </param>
    /// <param name="status"><c>New</c>, <c>InProgress</c> or <c>Resolved</c>.</param>
    /// <param name="from">The first business date to include, in the business's own time zone.</param>
    /// <param name="to">The last business date to include, inclusive.</param>
    /// <param name="urgent">When <c>true</c>, only machine faults and payment issues.</param>
    /// <param name="page">The page number, from 1.</param>
    /// <param name="pageSize">The page size: 25 by default, 100 at most.</param>
    /// <param name="cancellationToken">The request's own cancellation token.</param>
    [HttpGet]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<FeedbackInboxPageResponse>> List(
        [FromQuery] long? machineId,
        [FromQuery] string? category,
        [FromQuery] string? status,
        [FromQuery] DateTime? from,
        [FromQuery] DateTime? to,
        [FromQuery] bool? urgent,
        [FromQuery] int? page,
        [FromQuery] int? pageSize,
        CancellationToken cancellationToken)
    {
        var attempt = await _inbox.List(
            new FeedbackInboxQuery(machineId, category, status, from, to, urgent, page, pageSize),
            cancellationToken);

        return attempt.Page is { } listed
            ? Ok(new FeedbackInboxPageResponse(
                [.. listed.Items.Select(ToResponse)],
                listed.TotalCount,
                listed.Page,
                listed.PageSize,
                listed.HasMore))
            : Refused(attempt.Refusal);
    }

    /// <summary>The Dashboard alert's two figures (issue #1414). It makes no Nayax call at all.</summary>
    [HttpGet("counts")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public async Task<ActionResult<FeedbackCountsResponse>> Counts(CancellationToken cancellationToken)
    {
        var counts = await _inbox.Counts(cancellationToken);
        return Ok(new FeedbackCountsResponse(counts.NewCount, counts.NewUrgentCount));
    }

    /// <summary>One feedback item in full, with its private notes.</summary>
    [HttpGet("{id:long}")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<FeedbackDetailResponse>> Get(long id, CancellationToken cancellationToken)
    {
        var item = await _inbox.Find(id, cancellationToken);
        return item is null ? NotFound() : Ok(ToResponse(item));
    }

    /// <summary>Records what was done about one item: <c>New</c>, <c>InProgress</c> or <c>Resolved</c>.</summary>
    [HttpPost("{id:long}/status")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<FeedbackDetailResponse>> SetStatus(
        long id, FeedbackStatusRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return Result(await _inbox.SetStatus(id, request.Status, request.ExpectedRevision, cancellationToken));
    }

    /// <summary>Appends one private note. Notes are append-only: nothing edits or removes one.</summary>
    [HttpPost("{id:long}/notes")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<FeedbackDetailResponse>> AddNote(
        long id, FeedbackNoteRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return Result(await _inbox.AddNote(id, request.Note, request.ExpectedRevision, cancellationToken));
    }

    private ActionResult<FeedbackDetailResponse> Result(FeedbackWriteAttempt attempt) =>
        attempt.Outcome switch
        {
            FeedbackWriteOutcome.Succeeded => Ok(ToResponse(attempt.Item!)),
            FeedbackWriteOutcome.NotFound => NotFound(),
            FeedbackWriteOutcome.Conflict => Conflict(new ProblemDetails
            {
                Title = ConflictTitle,
                Detail = attempt.Refusal,
                Status = StatusCodes.Status409Conflict,
                // The item as it now stands, including the note that moved the revision, so the
                // caller can reapply their change instead of losing it.
                Extensions = { ["current"] = ToResponse(attempt.Item!) },
            }),
            _ => BadRequest(new ProblemDetails
            {
                Title = RefusedTitle,
                Detail = attempt.Refusal,
                Status = StatusCodes.Status400BadRequest,
            }),
        };

    private BadRequestObjectResult Refused(string? refusal) =>
        BadRequest(new ProblemDetails
        {
            Title = RefusedTitle,
            Detail = refusal,
            Status = StatusCodes.Status400BadRequest,
        });

    private static FeedbackInboxItemResponse ToResponse(FeedbackInboxItem item) =>
        new(
            item.Id,
            item.ReceivedAtUtc,
            item.MachineId,
            item.MachineName,
            item.SiteName,
            item.Category.ToString(),
            item.IsUrgent,
            item.Status.ToString(),
            item.Rating,
            item.Message,
            item.Revision,
            item.ResolvedAtUtc,
            item.StatusChangedAtUtc,
            item.NoteCount);

    private static FeedbackDetailResponse ToResponse(FeedbackDetail item) =>
        new(
            item.Id,
            item.ReceivedAtUtc,
            item.MachineId,
            item.MachineName,
            item.SiteName,
            item.Category.ToString(),
            item.IsUrgent,
            item.Status.ToString(),
            item.Rating,
            item.Message,
            item.ProductName,
            item.SelectionCode,
            item.ReplyEmail,
            item.Revision,
            item.ResolvedAtUtc,
            item.StatusChangedAtUtc,
            [.. item.Notes.Select(note => new FeedbackNoteResponse(note.Id, note.Note, note.CreatedAtUtc))]);
}
