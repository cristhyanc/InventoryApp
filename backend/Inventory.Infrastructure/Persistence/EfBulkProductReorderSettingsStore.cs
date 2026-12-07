using Inventory.Application.Products;
using Inventory.Domain.Products;
using Inventory.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace Inventory.Infrastructure.Persistence;

/// <summary>
/// The EF Core implementation of <see cref="IBulkProductReorderSettingsStore"/> (issue #1406): the
/// authoritative read of the submitted products, the comparison against the values the caller read
/// them as, and the write - all three one operation inside one transaction.
///
/// <para><strong>Three columns of one table are written, and nothing else is read or written at
/// all.</strong> <c>Products.LowStockThreshold</c>, <c>Products.RestockTo</c> and
/// <c>Products.UpdatedAt</c> are the whole write - not the name, SKU, description, unit label,
/// category, active state, GST rule, stock quantity, cost, costing quantity or inventory value - and
/// no purchase, purchase line, classification, stock movement, sale, supplier order, price-tracking
/// mapping or costing row is touched. <c>UpdatedAt</c> <em>is</em> written, unlike the GST rule's bulk
/// change, because these two settings are part of the catalogue record the product edit maintains:
/// changing them here is the same change <c>PUT api/products/{id}</c> makes, made for many products at
/// once.</para>
///
/// <para><strong>Tenant scoping is the central one.</strong> The read goes through
/// <see cref="AppDbContext"/>'s global query filters and the write through
/// <c>BusinessOwnershipEnforcer</c> on <c>SaveChanges</c>, so no predicate over <c>BusinessId</c>
/// appears here: another business's product id simply matches no row and is refused as unavailable,
/// with the same sentence as an id that exists nowhere. There is no <c>IgnoreQueryFilters</c>
/// statement and no write lease - an unresolved business matches no row at all, which is the
/// fail-closed behaviour rather than an exception to it.</para>
///
/// <para><strong>Only active products.</strong> The read filters on <c>IsActive</c> - the owner's
/// decision of 7 December 2026 - so a retired product is refused by the same sentence as an unknown
/// one: a product the business has taken out of use is not offered to purchase from, count, pick or
/// refill, so its reorder settings are not what a catalogue review is about. Reactivating it through
/// the product edit is how its settings become changeable again.</para>
///
/// <para><strong>The transaction is <c>BEGIN IMMEDIATE</c>, and the lock is taken before the
/// read</strong> (<see cref="SqliteWriteLockTransaction"/>, the shape every read-then-write decision
/// in this folder uses, and the one <see cref="EfBulkProductGstRuleStore"/> uses for the other bulk
/// product write). A deferred transaction would take its write lock after the read the comparison is
/// made against, which is precisely the window in which another caller's change makes the expected
/// values wrong. Every written row goes in a single <c>SaveChanges</c> inside that transaction and
/// the commit is the last thing this method does, so either all of them are stored or none is - a
/// failure anywhere, and every refusal, leaves the catalogue exactly as it was, because the
/// transaction is disposed without the commit.</para>
///
/// <para><strong>The rows are tracked and saved rather than updated in bulk by SQL.</strong>
/// <c>ExecuteUpdate</c> would be one statement per distinct value pair, and it would also bypass
/// <c>SaveChanges</c> - and with it the central ownership enforcement every write in this application
/// passes through. The per-row update is the deliberate choice, exactly as it is for the bulk GST
/// rule: this is a bounded, operator-initiated write of at most
/// <see cref="BulkProductReorderSettingsPolicy.MaximumItems"/> rows, and the boundary it keeps is
/// worth more than the statement count.</para>
/// </summary>
public sealed class EfBulkProductReorderSettingsStore : IBulkProductReorderSettingsStore
{
    private readonly AppDbContext _db;

    public EfBulkProductReorderSettingsStore(AppDbContext db)
    {
        _db = db;
    }

    /// <inheritdoc />
    public async Task<BulkProductReorderSettingsResult> ApplyAsync(
        IReadOnlyList<ProductReorderSettingsLine> lines,
        DateTime updatedAtUtc,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(lines);

        await using var transaction = await SqliteWriteLockTransaction
            .BeginAsync(_db, cancellationToken)
            .ConfigureAwait(false);

        // The authoritative read, inside the lock: the submitted products as they are now. Tracked,
        // because these are the rows the write below changes, and reached through the central tenant
        // filters, so what comes back is this business's own active products and nothing else.
        var ids = lines.Select(line => line.ProductId).Distinct().ToList();
        var products = await _db.Products
            .Where(product => ids.Contains(product.Id) && product.IsActive)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        var stored = products.ToDictionary(
            product => product.Id,
            product => new ProductReorderSettingsFacts(
                product.Id, product.LowStockThreshold, product.RestockTo));

        // An id this business cannot change refuses the whole batch, and is refused before the
        // comparison below, because "the values changed" would be a statement about a product the
        // caller cannot reach.
        var unavailable = BulkProductReorderSettingsPolicy.ValidateAgainstState(lines, stored);
        if (!unavailable.IsEmpty)
        {
            return BulkProductReorderSettingsResult.Refused(unavailable);
        }

        // The expected-value comparison, also inside the lock: what each product stores now against
        // what the caller read it as. A mismatch is somebody else's change, and applying anyway would
        // overwrite a decision nobody saw.
        var conflicts = BulkProductReorderSettingsPolicy.Conflicts(lines, stored);
        if (conflicts.Count > 0)
        {
            return BulkProductReorderSettingsResult.Conflicted(conflicts);
        }

        var byId = products.ToDictionary(product => product.Id);
        var changed = 0;

        foreach (var line in lines)
        {
            var product = byId[line.ProductId];
            if (!BulkProductReorderSettingsPolicy.IsChanged(line, stored[line.ProductId])) continue;

            product.LowStockThreshold = line.LowStockThreshold;
            product.RestockTo = line.RestockTo;
            product.UpdatedAt = updatedAtUtc;
            changed++;
        }

        // Saved even when nothing differs - the change tracker holds nothing, so this is one no-op
        // round trip rather than a branch that could diverge - and committed last, which is what makes
        // the whole batch all or nothing.
        await _db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);

        return BulkProductReorderSettingsResult.Applied(changed);
    }
}
