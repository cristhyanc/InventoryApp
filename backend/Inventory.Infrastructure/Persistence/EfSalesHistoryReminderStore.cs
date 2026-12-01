using Inventory.Application.Imports;
using Inventory.Domain.Tenancy;
using Inventory.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace Inventory.Infrastructure.Persistence;

/// <summary>
/// The EF adapter behind <see cref="ISalesHistoryReminderStore"/> (issue #1354), over six nullable
/// columns of the caller's own <c>Businesses</c> row.
///
/// <para><strong>Each write is one conditional <c>UPDATE</c>.</strong> The statement carries
/// "while still empty" in its own <c>WHERE</c> clause, so the comparison and the write cannot be
/// separated: two simultaneous successful imports, or two simultaneous dismissals, end as exactly one
/// recorded fact - whichever committed first - and every later call matches no row and changes
/// nothing. It is the shape <c>EfNayaxConnectionStore.ClaimSalesProviderAsync</c> claims a sales
/// provider with.</para>
///
/// <para><strong>The business is the context's own resolved scope.</strong> <c>Businesses</c> is not
/// tenant-owned and carries no query filter, so the business predicate is written out here, from
/// <see cref="AppDbContext.CurrentBusinessId"/> - the request's member's business, or the business a
/// hosted job's scope was resolved for - and never from a value a request supplied. An unresolved or
/// unscoped context reads nothing and writes nothing. <c>ExecuteUpdate</c> never reaches
/// <c>BusinessOwnershipEnforcer</c>, so the read-only support-session rule is applied here before
/// either write.</para>
/// </summary>
public sealed class EfSalesHistoryReminderStore : ISalesHistoryReminderStore
{
    private readonly AppDbContext _db;

    public EfSalesHistoryReminderStore(AppDbContext db)
    {
        _db = db;
    }

    /// <inheritdoc />
    public async Task<SalesHistoryReminderFacts> GetAsync(CancellationToken cancellationToken)
    {
        if (_db.CurrentBusinessId is not { } businessId)
            return SalesHistoryReminderFacts.None;

        var row = await _db.Businesses
            .AsNoTracking()
            .Where(business => business.Id == businessId)
            .Select(business => new
            {
                business.FirstSalesImportAtUtc,
                business.FirstSalesImportByDirectoryTenantId,
                business.FirstSalesImportByObjectId,
                business.SalesImportReminderDismissedAtUtc,
                business.SalesImportReminderDismissedByDirectoryTenantId,
                business.SalesImportReminderDismissedByObjectId,
            })
            .SingleOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);

        if (row is null)
            return SalesHistoryReminderFacts.None;

        return new SalesHistoryReminderFacts(
            AsUtc(row.FirstSalesImportAtUtc),
            Actor(row.FirstSalesImportByDirectoryTenantId, row.FirstSalesImportByObjectId),
            AsUtc(row.SalesImportReminderDismissedAtUtc),
            Actor(row.SalesImportReminderDismissedByDirectoryTenantId, row.SalesImportReminderDismissedByObjectId));
    }

    /// <inheritdoc />
    public async Task<bool> RecordFirstSalesImportAsync(
        ActorIdentity importedBy, DateTime importedAtUtc, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(importedBy);
        var businessId = RequireCurrentBusinessId();
        SetBasedWriteEnforcer.RequireWritableScope(_db);

        var updated = await _db.Businesses
            .Where(business => business.Id == businessId && business.FirstSalesImportAtUtc == null)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(business => business.FirstSalesImportAtUtc, importedAtUtc)
                    .SetProperty(
                        business => business.FirstSalesImportByDirectoryTenantId,
                        importedBy.DirectoryTenantId)
                    .SetProperty(business => business.FirstSalesImportByObjectId, importedBy.ObjectId),
                cancellationToken)
            .ConfigureAwait(false);

        return updated == 1;
    }

    /// <inheritdoc />
    public Task<bool> SettleCompletedHistoryImportAsync(
        DateTime settledAtUtc, CancellationToken cancellationToken) =>
        FirstSalesImportSettlement.TrySettleAsync(_db, settledAtUtc, cancellationToken);

    /// <inheritdoc />
    public async Task<bool> DismissAsync(
        ActorIdentity dismissedBy, DateTime dismissedAtUtc, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(dismissedBy);
        var businessId = RequireCurrentBusinessId();
        SetBasedWriteEnforcer.RequireWritableScope(_db);

        var updated = await _db.Businesses
            .Where(business => business.Id == businessId
                && business.SalesImportReminderDismissedAtUtc == null)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(business => business.SalesImportReminderDismissedAtUtc, dismissedAtUtc)
                    .SetProperty(
                        business => business.SalesImportReminderDismissedByDirectoryTenantId,
                        dismissedBy.DirectoryTenantId)
                    .SetProperty(
                        business => business.SalesImportReminderDismissedByObjectId,
                        dismissedBy.ObjectId),
                cancellationToken)
            .ConfigureAwait(false);

        return updated == 1;
    }

    /// <summary>
    /// A write needs exactly one resolved business: <c>ExecuteUpdate</c> bypasses the ownership
    /// enforcer, so an unscoped statement would otherwise carry no business at all.
    /// </summary>
    private int RequireCurrentBusinessId() =>
        _db.CurrentBusinessId
            ?? throw new CrossBusinessAccessException(
                "The sales history reminder cannot be written without a single resolved current "
                    + "business, so the write is refused.");

    /// <summary>SQLite returns a stored instant unspecified; every instant written here is UTC.</summary>
    private static DateTime? AsUtc(DateTime? value) =>
        value is { } instant ? DateTime.SpecifyKind(instant, DateTimeKind.Utc) : null;

    private static ActorIdentity? Actor(string? directoryTenantId, string? objectId) =>
        ActorIdentity.TryCreate(directoryTenantId, objectId, out var actor) ? actor : null;
}
