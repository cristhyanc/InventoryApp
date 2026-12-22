using Inventory.Application.Feedback.Inbox;
using Inventory.Domain.Feedback;
using Inventory.Infrastructure.Data;
using Inventory.Infrastructure.Models;
using Microsoft.EntityFrameworkCore;

namespace Inventory.Infrastructure.Persistence;

/// <summary>
/// The EF adapter of <see cref="IFeedbackInboxStore"/> (issue #1413). Every read and write is an
/// ordinary tenant-owned statement in the caller's own resolved scope: the central query filters
/// narrow it to the caller's business and <see cref="BusinessOwnershipEnforcer"/> stamps it, with
/// <strong>no <c>IgnoreQueryFilters</c> and no write lease at all</strong> - the one reviewed
/// filter-ignoring read and the one write window of the anonymous routes (issue #1425) belong to
/// <see cref="EfPublicFeedbackStore"/> and are not reached from here. That is also why another
/// business's feedback id simply finds nothing: the filter, not a predicate written here, is what
/// makes it a <c>404</c>.
///
/// <para><strong>One write-locked operation.</strong> <see cref="WriteAsync"/> takes SQLite's write
/// lock and then re-reads the item, compares the revision the caller presented and applies the
/// change, so the authoritative read, the comparison and the mutation are one operation and two
/// colleagues writing from the same revision cannot overwrite each other.</para>
///
/// <para><strong>One counting statement.</strong> <see cref="CountAsync"/> reads the Dashboard
/// alert's two figures as one aggregate, so the urgent count is always a subset of the total it sits
/// beside rather than a second read of a table that may have moved on between them.</para>
/// </summary>
public sealed class EfFeedbackInboxStore : IFeedbackInboxStore
{
    /// <summary>
    /// The urgent categories as an array, so SQLite sees one <c>IN</c> list. The vocabulary itself is
    /// <see cref="CustomerFeedbackInboxPolicy.UrgentCategories"/>'s and is never restated here.
    /// </summary>
    private static readonly CustomerFeedbackCategory[] UrgentCategories =
        [.. CustomerFeedbackInboxPolicy.UrgentCategories];

    private readonly AppDbContext _db;

    public EfFeedbackInboxStore(AppDbContext db)
    {
        _db = db;
    }

    /// <inheritdoc />
    public async Task<FeedbackInboxResult> ListAsync(
        FeedbackInboxFilter filter, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(filter);

        var matching = Matching(filter);
        var totalCount = await matching.CountAsync(cancellationToken).ConfigureAwait(false);

        var items = await matching
            .OrderByDescending(feedback => feedback.ReceivedAtUtc)
            // The row's own key breaks a tie, so paging over feedback received in the same instant
            // is stable rather than whatever order SQLite happens to produce.
            .ThenByDescending(feedback => feedback.Id)
            .Skip(filter.Skip)
            .Take(filter.Take)
            .Select(feedback => new
            {
                feedback.Id,
                feedback.ReceivedAtUtc,
                feedback.MachineId,
                MachineName = _db.Machines
                    .Where(machine => machine.Id == feedback.MachineId)
                    .Select(machine => machine.Name)
                    .FirstOrDefault(),
                feedback.Category,
                feedback.Status,
                feedback.Rating,
                feedback.Message,
                feedback.Revision,
                feedback.ResolvedAtUtc,
                feedback.StatusChangedAtUtc,
                NoteCount = _db.CustomerFeedbackNotes.Count(note => note.FeedbackId == feedback.Id),
            })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        var listed = items
            .Select(item => new FeedbackInboxItem(
                item.Id,
                item.ReceivedAtUtc,
                item.MachineId,
                item.MachineName ?? string.Empty,
                // Filled in by the use case from the one fleet read; this adapter makes no provider
                // call of any kind.
                null,
                item.Category,
                CustomerFeedbackInboxPolicy.IsUrgent(item.Category),
                item.Status,
                item.Rating,
                item.Message,
                item.Revision,
                item.ResolvedAtUtc,
                item.StatusChangedAtUtc,
                item.NoteCount))
            .ToList();

        return new FeedbackInboxResult(listed, totalCount);
    }

    /// <inheritdoc />
    public async Task<FeedbackCounts> CountAsync(CancellationToken cancellationToken)
    {
        // One statement, so the two figures describe one snapshot of the table. Counted separately
        // they could not: an urgent submission arriving between the two reads would be in the urgent
        // figure and not in the total it is supposed to be a subset of, so the Dashboard alert could
        // be handed one urgent item out of no new feedback at all. The urgent figure is a conditional
        // sum rather than a second filtered count so both aggregates sit in that one statement, and
        // the vocabulary of what is urgent is still the policy's.
        var counts = await _db.CustomerFeedback
            .AsNoTracking()
            .Where(feedback => feedback.Status == CustomerFeedbackStatus.New)
            .GroupBy(_ => 1)
            .Select(group => new
            {
                NewCount = group.Count(),
                NewUrgentCount = group.Sum(feedback => UrgentCategories.Contains(feedback.Category) ? 1 : 0),
            })
            .SingleOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);

        // No new feedback at all groups nothing, which is the two zeroes.
        return new FeedbackCounts(counts?.NewCount ?? 0, counts?.NewUrgentCount ?? 0);
    }

    /// <inheritdoc />
    public Task<FeedbackDetail?> FindAsync(long id, bool includeReplyEmail, CancellationToken cancellationToken) =>
        ReadDetailAsync(id, includeReplyEmail, cancellationToken);

    /// <inheritdoc />
    public async Task<FeedbackWriteAttempt> WriteAsync(
        FeedbackInboxWrite write, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(write);

        await using var transaction = await SqliteWriteLockTransaction.BeginAsync(_db, cancellationToken)
            .ConfigureAwait(false);

        var item = await _db.CustomerFeedback
            .FirstOrDefaultAsync(feedback => feedback.Id == write.FeedbackId, cancellationToken)
            .ConfigureAwait(false);
        if (item is null) return FeedbackWriteAttempt.NotFound();

        if (item.Revision != write.ExpectedRevision)
        {
            // Returned without committing: nothing was written, and the transaction's disposal ends
            // it. The caller is answered with the item as it now stands, including the note that
            // moved the revision, so their own change can be reapplied rather than lost.
            return FeedbackWriteAttempt.Conflict(
                CustomerFeedbackInboxPolicy.StaleRevisionRefusal,
                await RequireDetailAsync(item.Id, cancellationToken).ConfigureAwait(false));
        }

        if (write.Status is { } status)
        {
            item.Status = status;
            item.StatusChangedAtUtc = write.AtUtc;
            item.ResolvedAtUtc = CustomerFeedbackInboxPolicy.ResolvedAtFor(status, item.ResolvedAtUtc, write.AtUtc);
        }

        if (write.Note is { } note)
        {
            // Appended, never replaced: nothing in the inbox edits or removes a note.
            _db.CustomerFeedbackNotes.Add(new CustomerFeedbackNote
            {
                FeedbackId = item.Id,
                Note = note,
                AuthorDirectoryTenantId = write.Author.DirectoryTenantId,
                AuthorObjectId = write.Author.ObjectId,
                CreatedAtUtc = write.AtUtc,
            });
        }

        // Every committed change moves the revision, a note included, which is what makes the
        // comparison above protect a note as well as a status.
        item.Revision++;

        await _db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        var detail = await RequireDetailAsync(item.Id, cancellationToken).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);

        return FeedbackWriteAttempt.Succeeded(detail);
    }

    /// <summary>
    /// The item as a write answers with it. A write is only ever made by a real member of the
    /// business - a read-only support session and a role preview are refused by the central method
    /// rules before the controller runs - so the reply address is read here as it is for a member's
    /// own <c>GET</c>.
    /// </summary>
    private async Task<FeedbackDetail> RequireDetailAsync(long id, CancellationToken cancellationToken) =>
        await ReadDetailAsync(id, includeReplyEmail: true, cancellationToken).ConfigureAwait(false)
        ?? throw new InvalidOperationException($"Feedback {id} was read inside its own write transaction and vanished.");

    private async Task<FeedbackDetail?> ReadDetailAsync(
        long id, bool includeReplyEmail, CancellationToken cancellationToken)
    {
        var item = await DetailRows(id, includeReplyEmail)
            .FirstOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);
        if (item is null) return null;

        var notes = await _db.CustomerFeedbackNotes
            .AsNoTracking()
            .Where(note => note.FeedbackId == id)
            .OrderBy(note => note.CreatedAtUtc)
            .ThenBy(note => note.Id)
            .Select(note => new FeedbackNoteView(note.Id, note.Note, note.CreatedAtUtc))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return new FeedbackDetail(
            item.Id,
            item.ReceivedAtUtc,
            item.MachineId,
            item.MachineName ?? string.Empty,
            null,
            item.Category,
            CustomerFeedbackInboxPolicy.IsUrgent(item.Category),
            item.Status,
            item.Rating,
            item.Message,
            item.ProductName,
            item.SelectionCode,
            item.ReplyEmail,
            item.Revision,
            item.ResolvedAtUtc,
            item.StatusChangedAtUtc,
            notes);
    }

    /// <summary>
    /// One item's columns, in two statements that differ by exactly one projected value.
    ///
    /// <para>The branch is on the boolean rather than inside the projection on purpose: a
    /// <c>includeReplyEmail ? feedback.ReplyEmail : null</c> inside one expression would be
    /// parameterised into a <c>CASE</c> over the column, where this way the statement a support
    /// session or a role preview makes <strong>does not select the column at all</strong>. The
    /// customer's address stays in the database rather than being read and discarded.</para>
    /// </summary>
    private IQueryable<DetailRow> DetailRows(long id, bool includeReplyEmail) =>
        includeReplyEmail
            ? OneItem(id).Select(feedback => new DetailRow(
                feedback.Id,
                feedback.ReceivedAtUtc,
                feedback.MachineId,
                _db.Machines
                    .Where(machine => machine.Id == feedback.MachineId)
                    .Select(machine => machine.Name)
                    .FirstOrDefault(),
                feedback.Category,
                feedback.Status,
                feedback.Rating,
                feedback.Message,
                feedback.ProductName,
                feedback.SelectionCode,
                feedback.ReplyEmail,
                feedback.Revision,
                feedback.ResolvedAtUtc,
                feedback.StatusChangedAtUtc))
            : OneItem(id).Select(feedback => new DetailRow(
                feedback.Id,
                feedback.ReceivedAtUtc,
                feedback.MachineId,
                _db.Machines
                    .Where(machine => machine.Id == feedback.MachineId)
                    .Select(machine => machine.Name)
                    .FirstOrDefault(),
                feedback.Category,
                feedback.Status,
                feedback.Rating,
                feedback.Message,
                feedback.ProductName,
                feedback.SelectionCode,
                null,
                feedback.Revision,
                feedback.ResolvedAtUtc,
                feedback.StatusChangedAtUtc));

    private IQueryable<CustomerFeedbackItem> OneItem(long id) =>
        _db.CustomerFeedback.AsNoTracking().Where(feedback => feedback.Id == id);

    /// <summary>
    /// The filter's predicates and nothing else: no business predicate, because tenant ownership is
    /// enforced centrally, and no window or bound of this adapter's own.
    /// </summary>
    private IQueryable<CustomerFeedbackItem> Matching(FeedbackInboxFilter filter)
    {
        var matching = _db.CustomerFeedback.AsNoTracking();

        if (filter.MachineId is { } machineId)
            matching = matching.Where(feedback => feedback.MachineId == machineId);

        if (filter.Category is { } category)
            matching = matching.Where(feedback => feedback.Category == category);

        if (filter.Status is { } status)
            matching = matching.Where(feedback => feedback.Status == status);

        if (filter.UrgentOnly)
            matching = matching.Where(feedback => UrgentCategories.Contains(feedback.Category));

        if (filter.ReceivedFromUtc is { } from)
            matching = matching.Where(feedback => feedback.ReceivedAtUtc >= from);

        if (filter.ReceivedBeforeUtc is { } before)
            matching = matching.Where(feedback => feedback.ReceivedAtUtc < before);

        return matching;
    }

    /// <summary>
    /// One item's columns as the two statements of <see cref="DetailRows"/> project them. It is a
    /// named type rather than an anonymous one so both statements can be written against the same
    /// shape, which is what keeps them differing by exactly the one value they are about.
    /// </summary>
    private sealed record DetailRow(
        long Id,
        DateTime ReceivedAtUtc,
        long MachineId,
        string? MachineName,
        CustomerFeedbackCategory Category,
        CustomerFeedbackStatus Status,
        int? Rating,
        string Message,
        string? ProductName,
        string? SelectionCode,
        string? ReplyEmail,
        int Revision,
        DateTime? ResolvedAtUtc,
        DateTime? StatusChangedAtUtc);
}
