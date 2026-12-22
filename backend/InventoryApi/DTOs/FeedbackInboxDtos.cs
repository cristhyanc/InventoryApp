using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Mvc;

namespace InventoryApi.DTOs;

/// <summary>
/// The query-string filters for <c>GET /api/feedback</c> (issue #1413), bound as one object instead
/// of individual scalar parameters, the same grouping
/// <see cref="StockHistoryRequest"/> uses. Property declaration order is the published
/// query-parameter order, and each property keeps its original camelCase query-string name through
/// <see cref="FromQueryAttribute.Name"/> - otherwise ASP.NET Core publishes and binds the C#
/// (PascalCase) property name instead. Nothing here decides a filter's meaning or its bounds: an
/// unknown value is refused and a page is bounded by
/// <see cref="Inventory.Application.Feedback.Inbox.FeedbackInbox"/> and
/// <c>CustomerFeedbackInboxPolicy</c>, exactly as before.
/// </summary>
/// <param name="MachineId">One of the business's own machines.</param>
/// <param name="Category">
/// <c>ProductSuggestion</c>, <c>Restock</c>, <c>MachineFault</c>, <c>PaymentIssue</c> or <c>General</c>.
/// </param>
/// <param name="Status"><c>New</c>, <c>InProgress</c> or <c>Resolved</c>.</param>
/// <param name="From">The first business date to include, in the business's own time zone.</param>
/// <param name="To">
/// The last business date to include, inclusive. <c>9999-12-31</c> - the last date there is - leaves
/// the range open at the top, because nothing can be received after it.
/// </param>
/// <param name="Urgent">When <c>true</c>, only machine faults and payment issues.</param>
/// <param name="Page">
/// The page number, from 1. A page beyond the end of the business's own feedback is an empty page
/// reporting the total and the page it asked for, however far beyond the end it is.
/// </param>
/// <param name="PageSize">The page size: 25 by default, 100 at most.</param>
public sealed record FeedbackInboxListRequest(
    [property: FromQuery(Name = "machineId")] long? MachineId = null,
    [property: FromQuery(Name = "category")] string? Category = null,
    [property: FromQuery(Name = "status")] string? Status = null,
    [property: FromQuery(Name = "from")] DateTime? From = null,
    [property: FromQuery(Name = "to")] DateTime? To = null,
    [property: FromQuery(Name = "urgent")] bool? Urgent = null,
    [property: FromQuery(Name = "page")] int? Page = null,
    [property: FromQuery(Name = "pageSize")] int? PageSize = null);

/// <summary>
/// One row of the operator's feedback inbox (issue #1413). <c>Category</c> and <c>Status</c> are the
/// published names the filters also accept - never their stored numbers - and <c>IsUrgent</c> is the
/// one rule's answer, so a client never has to decide which categories are urgent for itself.
///
/// <para><c>SiteName</c> is the machine's current site, from the business's live Nayax fleet. It is
/// <c>null</c> for a business with no working Nayax connection, for a machine no provider names, for
/// a machine the fleet places at no site, in a read-only support session, and whenever the fleet read
/// fails - the inbox never fails with it. <c>Message</c> is the customer's own words as plain text;
/// nothing is interpreted as markup on the server.</para>
///
/// <para><c>Revision</c> is what a write must present. <c>NoteCount</c> is how many private notes the
/// item carries, so a list can show that a colleague has already written one.</para>
/// </summary>
public record FeedbackInboxItemResponse(
    long Id,
    DateTime ReceivedAtUtc,
    long MachineId,
    string MachineName,
    string? SiteName,
    string Category,
    bool IsUrgent,
    string Status,
    int? Rating,
    string Message,
    int Revision,
    DateTime? ResolvedAtUtc,
    DateTime? StatusChangedAtUtc,
    int NoteCount);

/// <summary>
/// One bounded page of the inbox, newest first (issue #1413). <c>Page</c> and <c>PageSize</c> are
/// what the server actually served, which may differ from what was asked for: the page size defaults
/// to 25 and is bounded at 100.
/// </summary>
public record FeedbackInboxPageResponse(
    IReadOnlyList<FeedbackInboxItemResponse> Items,
    int TotalCount,
    int Page,
    int PageSize,
    bool HasMore);

/// <summary>
/// The two figures the Dashboard's feedback alert reads (issue #1414): how much feedback is still
/// <c>New</c>, and how much of that is urgent. The urgent count is a subset of the other.
/// </summary>
public record FeedbackCountsResponse(int NewCount, int NewUrgentCount);

/// <summary>One private note on a feedback item, as plain text with the UTC instant it was written (issue #1413).</summary>
public record FeedbackNoteResponse(long Id, string Note, DateTime CreatedAtUtc);

/// <summary>
/// One feedback item in full (issue #1413), with everything
/// <see cref="FeedbackInboxItemResponse"/> carries plus the customer's own detail and the private
/// notes beside it, oldest first.
///
/// <para><c>ReplyEmail</c> is the address the customer offered for a reply by hand - nothing in this
/// application sends to it. <strong>The property is absent entirely unless the caller is a real
/// member of the business</strong>: in a read-only support session and under a role preview it is
/// never read, so there is nothing to serve (decision D3). It is also absent when the customer gave
/// no address, which is the same answer from the reader's point of view - there is nobody to reply
/// to.</para>
/// </summary>
public record FeedbackDetailResponse(
    long Id,
    DateTime ReceivedAtUtc,
    long MachineId,
    string MachineName,
    string? SiteName,
    string Category,
    bool IsUrgent,
    string Status,
    int? Rating,
    string Message,
    string? ProductName,
    string? SelectionCode,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? ReplyEmail,
    int Revision,
    DateTime? ResolvedAtUtc,
    DateTime? StatusChangedAtUtc,
    IReadOnlyList<FeedbackNoteResponse> Notes);

/// <summary>
/// Moves one feedback item to <c>Status</c> - <c>New</c>, <c>InProgress</c> or <c>Resolved</c>,
/// reopening a resolved item included - presenting the <c>ExpectedRevision</c> the caller read
/// (issue #1413).
/// </summary>
public record FeedbackStatusRequest(string? Status, int? ExpectedRevision);

/// <summary>
/// Appends one private note of 1-1000 characters to a feedback item, presenting the
/// <c>ExpectedRevision</c> the caller read (issue #1413). Notes are append-only.
/// </summary>
public record FeedbackNoteRequest(string? Note, int? ExpectedRevision);
