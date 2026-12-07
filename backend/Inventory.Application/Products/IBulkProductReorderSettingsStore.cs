using Inventory.Domain.Products;

namespace Inventory.Application.Products;

/// <summary>
/// Narrow persistence port for the batch reorder-settings change (issue #1406), owned by the
/// Application layer.
///
/// <para>It reads and writes through the caller's business scope - the <c>AppDbContext</c> tenant
/// query filters and the ownership stamp on save - so it carries no business predicate of its own and
/// cannot reach another business's product. It is a separate port from <see cref="IProductStore"/>
/// rather than one more method on it, for the reason <see cref="IBulkProductGstRuleStore"/> is: that
/// port is the product create/update/delete orchestration and nothing on it touches more than one
/// named product, while a method that writes a catalogue's worth of rows in one transaction belongs
/// where it can be read, reviewed and tested as the one thing it is.</para>
///
/// <para>The port has exactly one method, it takes no predicate, column list, filter, page or sort,
/// and there is no read method beside it: "which products?" is answered by the items the caller
/// submitted and by nothing else, and the values those items are compared against are read inside
/// the write's own transaction rather than by a separate call a caller could skip.</para>
/// </summary>
public interface IBulkProductReorderSettingsStore
{
    /// <summary>
    /// Changes the Low Stock Threshold and Restock To of the submitted products as <strong>one</strong>
    /// transaction: either every item that differs from what is stored is written, or none is.
    ///
    /// <para>The authoritative read, the comparison against each item's expected values
    /// (<see cref="BulkProductReorderSettingsPolicy.Conflicts"/>) and the write are one operation
    /// inside that transaction, which on SQLite is <c>BEGIN IMMEDIATE</c> so the write lock is held
    /// <em>before</em> the read: a product whose settings moved between the caller's read and this
    /// write refuses the whole batch instead of silently overwriting somebody else's change.</para>
    ///
    /// <para>It writes <c>LowStockThreshold</c>, <c>RestockTo</c> and <c>UpdatedAt</c>, and only for
    /// the items whose values differ from the stored ones
    /// (<see cref="BulkProductReorderSettingsPolicy.IsChanged"/>). No name, SKU, unit label,
    /// description, category, active state, GST rule, price tracking, stock quantity, cost, costing
    /// quantity, inventory value or stock movement is touched, and no product is created, retired or
    /// deleted.</para>
    /// </summary>
    /// <param name="lines">
    /// Every item, already judged on its own shape: present, complete, valid by
    /// <see cref="ProductRestockPolicy"/> and naming each product at most once.
    /// </param>
    /// <param name="updatedAtUtc">
    /// The instant to stamp on the products this call writes, taken from the Application clock so the
    /// whole batch carries one instant and the behaviour is testable.
    /// </param>
    /// <param name="cancellationToken">The request's cancellation token.</param>
    /// <returns>
    /// The applied count, the refusal for the items naming a product this business cannot change, or
    /// the conflicting products with the values they carry now. Nothing is written on either refusal.
    /// </returns>
    Task<BulkProductReorderSettingsResult> ApplyAsync(
        IReadOnlyList<ProductReorderSettingsLine> lines,
        DateTime updatedAtUtc,
        CancellationToken cancellationToken);
}
