using Inventory.Application.Feedback.Retention;
using Inventory.Domain.Feedback;
using Inventory.Infrastructure.Data;
using Inventory.Infrastructure.Models;
using Microsoft.EntityFrameworkCore;

namespace Inventory.Infrastructure.Persistence;

/// <summary>
/// The EF adapter of <see cref="IFeedbackReplyEmailRetentionStore"/> (issue #1434): decision D6's
/// erasure, as one write-locked step over the current business's own rows.
///
/// <para><strong>It is an ordinary tenant-owned write.</strong> The scope the daily sweep opens has
/// resolved exactly one business, so the central query filters narrow the read to that business and
/// <see cref="BusinessOwnershipEnforcer"/> checks the write - with <strong>no
/// <c>IgnoreQueryFilters</c>, no write lease and no business predicate written here</strong>. The one
/// reviewed filter-ignoring link read and the one denied-scope write window of the anonymous routes
/// (issue #1425) belong to <see cref="EfPublicFeedbackStore"/> and are not reached from here, and the
/// inbox's own statements (issue #1413) are <see cref="EfFeedbackInboxStore"/>'s.</para>
///
/// <para><strong>The read and the write are one operation.</strong> The step runs inside
/// <see cref="SqliteWriteLockTransaction"/>, which is the same <c>BEGIN IMMEDIATE</c> lock the
/// operator inbox's own write takes: an operator reopening an item cannot slip between this adapter
/// reading it as due and clearing its address, so "an item reopened before the 90 days keeps its
/// address" stays true under a simultaneous reopen instead of only in the quiet case.</para>
///
/// <para><strong>It changes exactly one column.</strong> The rows are loaded and
/// <see cref="CustomerFeedbackItem.ReplyEmail"/> set to <see langword="null"/>, so the message, the
/// rating, the selection code, the product name, the status, the instants and the notes beside them
/// are all left exactly as they were - and the write goes through <c>SaveChanges</c>, and therefore
/// through the central ownership enforcer, rather than as a bulk statement that would bypass it.
/// <strong>The revision is deliberately not moved</strong>: it is the operator inbox's
/// optimistic-concurrency token, and an erasure that bumped it would refuse a colleague's in-flight
/// note for a change no operator made and no inbox write can undo - nothing in the inbox writes a
/// reply address, so a stale copy of one cannot be saved back.</para>
/// </summary>
public sealed class EfFeedbackReplyEmailRetentionStore : IFeedbackReplyEmailRetentionStore
{
    private readonly AppDbContext _db;

    public EfFeedbackReplyEmailRetentionStore(AppDbContext db)
    {
        _db = db;
    }

    /// <inheritdoc />
    public async Task<int> EraseRepliesResolvedOnOrBeforeAsync(
        DateTime cutoffUtc, int maxRows, CancellationToken cancellationToken)
    {
        if (maxRows <= 0) return 0;

        await using var transaction = await SqliteWriteLockTransaction.BeginAsync(_db, cancellationToken)
            .ConfigureAwait(false);

        // The three conditions CustomerFeedbackRetentionPolicy.IsReplyEmailDue states, in SQL:
        // resolved, resolved long enough ago, and still carrying an address. The last one is what
        // makes a second run erase nothing - and what keeps this statement from rewriting rows that
        // are already as the promise requires.
        var due = await _db.CustomerFeedback
            .Where(feedback =>
                feedback.Status == CustomerFeedbackStatus.Resolved
                && feedback.ReplyEmail != null
                && feedback.ResolvedAtUtc != null
                && feedback.ResolvedAtUtc <= cutoffUtc)
            // Oldest first, so a business with a backlog longer than one step erases the longest-held
            // addresses first and a step is a stable, repeatable slice rather than whatever order
            // SQLite happens to produce.
            .OrderBy(feedback => feedback.ResolvedAtUtc)
            .ThenBy(feedback => feedback.Id)
            .Take(maxRows)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        if (due.Count == 0) return 0;

        foreach (var feedback in due)
        {
            feedback.ReplyEmail = null;
        }

        await _db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);

        return due.Count;
    }
}
