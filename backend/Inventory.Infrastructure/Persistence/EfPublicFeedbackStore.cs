using Inventory.Application.Feedback.Public;
using Inventory.Domain.Feedback;
using Inventory.Domain.Tenancy;
using Inventory.Infrastructure.Data;
using Inventory.Infrastructure.Models;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace Inventory.Infrastructure.Persistence;

/// <summary>
/// The EF Core implementation of <see cref="IPublicFeedbackStore"/> (issue #1425): the persistence
/// of the two anonymous customer feedback routes.
///
/// <para><strong>One reviewed read.</strong> Both routes run under a denied
/// <c>BusinessScope</c>, so every tenant query filter matches nothing. <see cref="FindLinkAsync"/>
/// is the one <c>IgnoreQueryFilters</c> statement this adapter makes (the reviewed exception of
/// decision D1): it finds the link by its token's hash and projects only the link id, business id,
/// machine id, public label and whether the link is usable - enabled, not retired, its machine
/// active and its business <c>Active</c>. Nothing else of any business is read.</para>
///
/// <para><strong>One write window.</strong> A submission reads the link and inserts the feedback row
/// inside one <c>BEGIN IMMEDIATE</c> transaction, and the insert goes through
/// <see cref="AppDbContext.BeginCustomerFeedbackWrite"/> with the business id the link row carried.
/// The business key is <em>not</em> set here - the enforcer stamps it from the lease - and the
/// machine id and link id come from the same row, so nothing the request supplied chooses an
/// owner.</para>
///
/// <para><strong>Retries.</strong> The unique <c>(BusinessId, LinkId, ClientRequestId)</c> index is what holds a
/// retried submission to one row: the insert is refused by the database and answered as already
/// stored, so no read of feedback rows is needed at all. The same holds when the caller's limits are
/// spent (<c>admitNew</c> false): the insert is still made, so a retry is still recognised by the
/// index, but an insert that succeeds - a new submission - is rolled back with the transaction and
/// answered <see cref="PublicFeedbackStoreOutcome.NotAdmitted"/>. Before taking the write lock for
/// that probe the link is looked up once without it, so a refused attempt with a token that names no
/// usable link never queues behind other writers.</para>
/// </summary>
public sealed class EfPublicFeedbackStore : IPublicFeedbackStore
{
    /// <summary>SQLITE_CONSTRAINT, the primary result code a unique-index violation reports.</summary>
    private const int SqliteConstraintViolation = 19;

    /// <summary>The columns of the retry index, as SQLite names them in a violation message.</summary>
    private static readonly string[] RetryIndexColumns =
        ["CustomerFeedback.BusinessId", "CustomerFeedback.LinkId", "CustomerFeedback.ClientRequestId"];

    private readonly AppDbContext _db;

    public EfPublicFeedbackStore(AppDbContext db)
    {
        _db = db;
    }

    /// <inheritdoc />
    public async Task<string?> FindPublicLabelAsync(string tokenHash, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(tokenHash);

        var link = await FindLinkAsync(tokenHash, cancellationToken).ConfigureAwait(false);
        return link?.PublicLabel;
    }

    /// <inheritdoc />
    public async Task<PublicFeedbackStoreResult> SubmitAsync(
        string tokenHash, PublicFeedbackRecord record, bool admitNew, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(tokenHash);
        ArgumentNullException.ThrowIfNull(record);

        if (!admitNew && await FindLinkAsync(tokenHash, cancellationToken).ConfigureAwait(false) is null)
        {
            return new PublicFeedbackStoreResult(PublicFeedbackStoreOutcome.Unavailable, null, null);
        }

        await using var transaction = await SqliteWriteLockTransaction.BeginAsync(_db, cancellationToken)
            .ConfigureAwait(false);

        var link = await FindLinkAsync(tokenHash, cancellationToken).ConfigureAwait(false);
        if (link is null)
        {
            return new PublicFeedbackStoreResult(PublicFeedbackStoreOutcome.Unavailable, null, null);
        }

        var feedback = record.Feedback;
        var item = new CustomerFeedbackItem
        {
            // Deliberately no BusinessId: the lease below names the business the link row carried,
            // and the enforcer is what writes the key.
            MachineId = link.MachineId,
            LinkId = link.Id,
            ClientRequestId = record.ClientRequestId,
            Category = feedback.Category,
            Message = feedback.Message,
            Rating = feedback.Rating,
            SelectionCode = feedback.SelectionCode,
            ProductName = feedback.ProductName,
            ReplyEmail = feedback.ReplyEmail,
            ReceivedAtUtc = record.ReceivedAtUtc,
            Status = CustomerFeedbackStatus.New,
        };
        _db.CustomerFeedback.Add(item);

        try
        {
            // One save, one lease: the window is open for exactly this statement.
            using (_db.BeginCustomerFeedbackWrite(link.BusinessId))
            {
                await _db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            }
        }
        catch (DbUpdateException exception) when (IsRetryOf(exception))
        {
            // The same request id for the same link was stored before: nothing new is written, and
            // the transaction's disposal ends it.
            _db.Entry(item).State = EntityState.Detached;
            return new PublicFeedbackStoreResult(PublicFeedbackStoreOutcome.AlreadyStored, link.Id, link.BusinessId);
        }

        if (!admitNew)
        {
            // A new submission while the caller's limits are spent: the transaction's disposal rolls
            // the insert back, so nothing is written.
            _db.Entry(item).State = EntityState.Detached;
            return new PublicFeedbackStoreResult(PublicFeedbackStoreOutcome.NotAdmitted, link.Id, link.BusinessId);
        }

        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return new PublicFeedbackStoreResult(PublicFeedbackStoreOutcome.Stored, link.Id, link.BusinessId);
    }

    /// <summary>
    /// The one reviewed <c>IgnoreQueryFilters</c> read (issue #1425): the link whose token hashes to
    /// <paramref name="tokenHash"/>, projected to five values, or <c>null</c> when no link, more than
    /// one link (a hash collision across businesses, which fails closed), or an unusable link
    /// matches. Every unavailable case returns the same <c>null</c> from the same single statement.
    /// </summary>
    private async Task<LinkTarget?> FindLinkAsync(string tokenHash, CancellationToken cancellationToken)
    {
        var matches = await _db.MachineFeedbackLinks
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(link => link.TokenHash == tokenHash)
            .Select(link => new LinkTarget(
                link.Id,
                link.BusinessId,
                link.MachineId,
                link.PublicLabel,
                link.IsEnabled
                    && link.RetiredAtUtc == null
                    && _db.Machines.Any(machine =>
                        machine.BusinessId == link.BusinessId
                        && machine.Id == link.MachineId
                        && machine.IsActive)
                    && _db.Businesses.Any(business =>
                        business.Id == link.BusinessId
                        && business.Status == BusinessStatus.Active)))
            .Take(2)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return matches is [{ IsUsable: true } only] ? only : null;
    }

    private static bool IsRetryOf(Exception exception)
    {
        for (var current = exception; current is not null; current = current.InnerException)
        {
            if (current is SqliteException { SqliteErrorCode: SqliteConstraintViolation } sqlite
                && RetryIndexColumns.All(column => sqlite.Message.Contains(column, StringComparison.Ordinal)))
            {
                return true;
            }
        }

        return false;
    }

    private sealed record LinkTarget(int Id, int BusinessId, long MachineId, string PublicLabel, bool IsUsable);
}
