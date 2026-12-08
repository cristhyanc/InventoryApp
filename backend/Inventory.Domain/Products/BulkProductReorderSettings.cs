namespace Inventory.Domain.Products;

/// <summary>
/// One item of a reorder-settings batch exactly as the caller submitted it (issue #1406): the product
/// to change, the two values the caller read it as, and the two values it is to carry.
///
/// <para>Every value but the product id is nullable because that is what the wire can carry, not
/// because an item without one is valid. An omitted number binds to <c>0</c>, which is a legitimate
/// threshold and a legitimate stored value, so a missing <c>expectedLowStockThreshold</c> would
/// otherwise read as "I read it as zero" and could pass the comparison by accident.
/// <see cref="BulkProductReorderSettingsPolicy"/> refuses an item that omits any of them.</para>
///
/// <para>There is deliberately no business here, and no field for one: the business is resolved from
/// the authenticated actor's membership (AGENTS.md § Tenant ownership and data isolation).</para>
/// </summary>
public sealed record ProductReorderSettingsItem(
    long ProductId,
    int? ExpectedLowStockThreshold,
    int? ExpectedRestockTo,
    int? LowStockThreshold,
    int? RestockTo);

/// <summary>
/// One item that has passed <see cref="BulkProductReorderSettingsPolicy.ValidateRequestShape"/>: the
/// same five values with none of them in question. A separate record rather than the nullable one
/// carried further, so nothing downstream - the policy's state half, the port, the adapter - has to
/// decide what an item with no value would mean.
/// </summary>
public sealed record ProductReorderSettingsLine(
    long ProductId,
    int ExpectedLowStockThreshold,
    int ExpectedRestockTo,
    int LowStockThreshold,
    int RestockTo);

/// <summary>
/// What one product currently stores, read inside the write's own transaction: the two settings a
/// batch compares against and may write. Only a product the caller's business owns and still offers
/// has one - an unknown, another business's and a retired product alike are simply absent.
/// </summary>
public sealed record ProductReorderSettingsFacts(long ProductId, int LowStockThreshold, int RestockTo);

/// <summary>
/// One refusal about one submitted item, naming the product it is about and the sentence to show for
/// it. The sentence is the policy's own - <see cref="ProductRestockPolicy"/>'s for an invalid pair -
/// so a caller reads the same words here as when it changes one product.
/// </summary>
public sealed record ProductReorderSettingsItemRefusal(long ProductId, string Message);

/// <summary>
/// One product whose stored settings are not the ones the caller read, with the values it carries
/// <em>now</em> - the figures a client needs to show what it would be overwriting, and the only thing
/// that makes "read them again and resubmit" actionable.
/// </summary>
public sealed record ProductReorderSettingsConflict(
    long ProductId, int LowStockThreshold, int RestockTo);

/// <summary>
/// Everything wrong with one reorder-settings batch. An empty rejection is the only thing that lets
/// the batch proceed: any refusal at all, about the request or about a single item, refuses the whole
/// batch, because a batch that changes some of its products is exactly the half-saved catalogue
/// review this endpoint exists to remove.
///
/// <para><see cref="Request"/> holds the refusals that are about the request rather than about a
/// product - no items, too many items, an item that is not there at all - so a refusal never has to
/// invent a product id to be reported under.</para>
/// </summary>
public sealed record BulkProductReorderSettingsRejection(
    IReadOnlyList<string> Request,
    IReadOnlyList<ProductReorderSettingsItemRefusal> Items)
{
    /// <summary>Nothing was refused, which is the only state the batch may proceed from.</summary>
    public bool IsEmpty => Request.Count == 0 && Items.Count == 0;

    /// <summary>No refusal at all.</summary>
    public static BulkProductReorderSettingsRejection None { get; } = new([], []);
}
