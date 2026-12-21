using System.Text.Json.Serialization;

namespace InventoryApi.DTOs;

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
