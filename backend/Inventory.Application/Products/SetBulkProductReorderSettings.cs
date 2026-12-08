using Inventory.Application.Time;
using Inventory.Domain.Products;

namespace Inventory.Application.Products;

/// <summary>
/// Changes the Low Stock Threshold and Restock To of a list of this business's products in one
/// confirmed step (issue #1406), all or nothing, and only ever exactly those two settings.
///
/// <para><strong>Why it exists beside <see cref="UpdateProduct"/>.</strong> That use case writes the
/// whole product - name, SKU, description, unit label, category and active state - so a
/// catalogue-wide review of the reorder settings was one Edit Product save per product, each
/// resending every other field and each able to fail on its own. This use case writes the two
/// settings of many products in one transaction and touches nothing else. The single-product edit is
/// untouched, and a change to any other field still goes there.</para>
///
/// <para><strong>Validation first, then the write.</strong>
/// <see cref="BulkProductReorderSettingsPolicy.ValidateRequestShape"/> judges the request on its own -
/// its size, each item's presence and values, <see cref="ProductRestockPolicy"/> on each pair, and a
/// product named twice - before the database is reached at all, so a malformed request reads nothing,
/// writes nothing and makes no other caller wait on the write lock. Everything that depends on stored
/// state - whether this business can change the product at all, and whether the values the caller
/// read are still the stored ones - is decided inside the write's own transaction by
/// <see cref="IBulkProductReorderSettingsStore"/>, because a check taken outside it is a check two
/// callers can both pass.</para>
///
/// <para><strong>Which business is never asked.</strong> The request carries items and nothing else;
/// the business comes from the authenticated actor's membership and the rows are reached through the
/// central tenant query filters and stamped by <c>BusinessOwnershipEnforcer</c> on save, so no route,
/// query, body or header value can aim this at another business and an unresolved business reads and
/// writes nothing. Which <em>roles</em> may call it is the endpoint's existing <c>Inventory.Operate</c>
/// capability - the same one the single-product edit uses - decided by the authorization middleware
/// before this runs, and a read-only support session and a role preview are refused by their own
/// central method rules because the endpoint is a <c>POST</c>.</para>
///
/// <para><strong>It is not a product edit, a reorder calculation or a stock movement.</strong> It
/// writes two settings and <c>UpdatedAt</c>; what those settings <em>mean</em> stays
/// <c>ProductReorderPolicy</c>'s, no quantity, cost, valuation or movement is touched, and nothing is
/// ordered, picked or counted by it (AGENTS.md § Inventory and historical costing invariants).</para>
/// </summary>
public sealed class SetBulkProductReorderSettings
{
    private readonly IBulkProductReorderSettingsStore _store;
    private readonly IClock _clock;

    public SetBulkProductReorderSettings(IBulkProductReorderSettingsStore store, IClock clock)
    {
        _store = store;
        _clock = clock;
    }

    public async Task<BulkProductReorderSettingsResult> Handle(
        SetBulkProductReorderSettingsRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        // A body with no items at all is the same request as an empty list - neither names a product
        // to change - so it is refused by the same rule rather than by a second one here.
        var submitted = request.Items ?? [];

        var shape = BulkProductReorderSettingsPolicy.ValidateRequestShape(submitted);
        if (!shape.IsEmpty)
        {
            return BulkProductReorderSettingsResult.Refused(shape);
        }

        // An item that is not there, and one that omits a value, are both refusals above, so an
        // accepted shape is also the proof that every item is complete: from here on they are lines.
        List<ProductReorderSettingsLine> lines =
        [
            .. submitted.Select(item => new ProductReorderSettingsLine(
                item!.ProductId,
                item.ExpectedLowStockThreshold!.Value,
                item.ExpectedRestockTo!.Value,
                item.LowStockThreshold!.Value,
                item.RestockTo!.Value)),
        ];

        return await _store
            .ApplyAsync(lines, _clock.UtcNow, cancellationToken)
            .ConfigureAwait(false);
    }
}
