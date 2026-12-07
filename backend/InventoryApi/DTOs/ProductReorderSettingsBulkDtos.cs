namespace InventoryApi.DTOs;

/// <summary>
/// One item a client posts to <c>POST /api/products/reorder-settings/bulk</c> (issue #1406): a
/// product of the caller's own business, the two reorder settings it was read as, and the two it is to
/// carry.
///
/// <para>The four values are nullable so that an item which omits one is refused by
/// <c>Inventory.Domain.Products.BulkProductReorderSettingsPolicy</c> with the sentence for it, rather
/// than bound to <c>0</c> - a legitimate threshold, and a legitimate stored value, so a missing
/// expected value could otherwise pass the concurrency comparison by accident.</para>
///
/// <para>They are <c>int</c>s, so a fractional value is refused by model binding before any rule runs;
/// the rules that a threshold is not negative and that Restock To is at least the threshold are
/// <c>ProductRestockPolicy</c>'s, the same ones the single-product create and edit apply.</para>
/// </summary>
public sealed record ProductReorderSettingsBulkItemRequest(
    long ProductId,
    int? ExpectedLowStockThreshold,
    int? ExpectedRestockTo,
    int? LowStockThreshold,
    int? RestockTo);

/// <summary>
/// The batch a client posts to <c>POST /api/products/reorder-settings/bulk</c> (issue #1406): the
/// items, and nothing else.
///
/// <para>No owning business and no business field (AGENTS.md § Tenant ownership and data isolation):
/// the business is resolved from the caller's membership, and the products are the ones the items
/// name. No filter, search, category or page either - a batch changes exactly the products it
/// lists.</para>
///
/// <para><see cref="Items"/> is a nullable list of nullable items because that is what the wire can
/// carry: a body with no <c>items</c> and a body whose array holds <c>null</c> are both refused with
/// <c>400</c> by the Domain policy, rather than producing a <c>500</c> on the first read of a
/// property.</para>
/// </summary>
public sealed record ProductReorderSettingsBulkRequest(
    IReadOnlyList<ProductReorderSettingsBulkItemRequest?>? Items);

/// <summary>
/// What <c>POST /api/products/reorder-settings/bulk</c> answers when the batch was applied: how many
/// products it actually changed.
///
/// <para>It is the write's own count - the products whose stored values differed from the submitted
/// ones - rather than the number of items sent, so a client that resubmits a reviewed catalogue is
/// told how much of it had moved.</para>
/// </summary>
public sealed record ProductReorderSettingsBulkAppliedResponse(int ChangedCount);

/// <summary>
/// One refused item of a <c>400</c>: the product it is about, and the rule's own sentence for it.
/// </summary>
public sealed record ProductReorderSettingsBulkRefusedItemResponse(long ProductId, string Message);

/// <summary>
/// One conflicting product of a <c>409</c>: the product, and the two reorder settings it carries
/// <em>now</em> - what a client needs in order to show what it would have overwritten and to resubmit
/// against the current values.
/// </summary>
public sealed record ProductReorderSettingsBulkConflictResponse(
    long ProductId, int LowStockThreshold, int RestockTo);
