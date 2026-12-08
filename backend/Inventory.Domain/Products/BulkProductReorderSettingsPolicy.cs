namespace Inventory.Domain.Products;

/// <summary>
/// The rules of changing the Low Stock Threshold and Restock To of many products in one confirmed
/// step (issue #1406): what a request may ask for, which product it can reach, when a confirmed
/// change is refused because the stored values have moved, and which items are written at all.
///
/// <para><strong>It is <see cref="ProductRestockPolicy"/>'s companion, not a second rule.</strong>
/// What a valid pair of settings <em>is</em> stays that policy's single answer, and every item of a
/// batch is judged by it, so a batch cannot store a pair the single-product edit would refuse. What
/// is here is only what doing it to many products at once adds: a cap, the uniqueness of the products
/// named, the expected-value comparison, and which items differ from what is stored.</para>
///
/// <para><strong>It is in two halves, and which half a rule is in matters.</strong>
/// <see cref="ValidateRequestShape"/> judges the request on its own - its size, each item's presence,
/// its values and a product named twice - and needs no stored state, so a malformed request is
/// refused before anything is read and before the write lock every other caller waits on is taken.
/// <see cref="ValidateAgainstState"/> and <see cref="Conflicts"/> judge the same request against the
/// products as the write's own transaction read them, which is what makes the comparison
/// authoritative rather than a guess about what happened in between.</para>
///
/// <para><strong>Every refusal refuses the whole batch</strong>, and every refusal is reported rather
/// than only the first: one request changes every item or none of them, and an operator fixing one
/// row per round trip is the workflow this replaces.</para>
///
/// <para>It stores nothing and reads nothing, like every policy in this folder: the stored facts are
/// read inside the write's own transaction and handed here.</para>
/// </summary>
public static class BulkProductReorderSettingsPolicy
{
    /// <summary>
    /// The most products one request may change - the repository owner's decision of 7 December 2026.
    /// A catalogue-wide review is the workload this endpoint exists for, and this is far above any
    /// real catalogue; what it bounds is the work a single request can ask for inside the write lock,
    /// which every other caller waits on.
    /// </summary>
    public const int MaximumItems = 500;

    public const string ItemsRequiredMessage =
        "A reorder settings change must carry at least one product.";

    public static readonly string TooManyItemsMessage =
        $"A reorder settings change may carry at most {MaximumItems} products in one request.";

    /// <summary>
    /// What a caller is told about an item that is not there at all. A JSON array may carry a missing
    /// value as an element - <c>"items": [null]</c> - whatever the element type says, and such an item
    /// names no product, so it is reported as a refusal about the request rather than under a product
    /// id this policy would have to invent.
    /// </summary>
    public const string MissingItemMessage = "One of the items in the request is missing.";

    public const string DuplicateProductMessage =
        "This product appears more than once in the request.";

    /// <summary>
    /// What a caller is told about an item that does not carry both values it is asking to store. An
    /// omitted number binds to <c>0</c>, which is a legitimate threshold, so an incomplete item is
    /// refused rather than read as a request to store zero.
    /// </summary>
    public const string ValuesRequiredMessage =
        "This item must carry both the Low Stock Threshold and the Restock To to store.";

    /// <summary>
    /// What a caller is told about an item that does not carry the two values it read the product as.
    /// They are the whole concurrency token, so a missing one is an incomplete request rather than a
    /// confirmation of zero - the distinction the master-product edit makes for the same reason.
    /// </summary>
    public const string ExpectedValuesRequiredMessage =
        "This item must carry the Low Stock Threshold and Restock To the product was read as.";

    /// <summary>
    /// The one sentence for every product a batch cannot reach: one this business does not have, one
    /// that is another business's, and one of its own that is retired. It is deliberately the same
    /// sentence for all three, so a refusal cannot tell a caller whether an id exists somewhere else -
    /// the rule <c>PickListRefillPolicy</c>'s machine refusal follows for the same reason.
    /// </summary>
    public const string UnavailableProductMessage =
        "This product is not one of this business's products that reorder settings can be changed for.";

    /// <summary>
    /// What a client is told when the whole batch is refused because some of its items are: the
    /// per-product sentences are beside it, and this says what happened to the request.
    /// </summary>
    public const string RefusedSummaryMessage =
        "No reorder settings were changed. The products listed were refused, and a batch changes "
            + "every product in it or none of them.";

    /// <summary>
    /// What a client is told when the stored values of some items are not the ones it read: the
    /// conflicting products and their current values are beside it, and nothing was written.
    /// </summary>
    public const string ConflictMessage =
        "No reorder settings were changed. The reorder settings of the products listed changed since "
            + "they were read. Read them again and resubmit.";

    /// <summary>
    /// Everything that can be decided from the request alone, before any read: its size, and each
    /// item's presence, values, settings and uniqueness.
    /// </summary>
    /// <param name="items">
    /// Every submitted item, in the order the caller sent them. An element may be
    /// <see langword="null"/>: that is an item a caller sent as a missing value, which this is the one
    /// place that refuses, so nothing downstream has to be defensive about it.
    /// </param>
    public static BulkProductReorderSettingsRejection ValidateRequestShape(
        IReadOnlyList<ProductReorderSettingsItem?> items)
    {
        ArgumentNullException.ThrowIfNull(items);

        List<string> request = [];

        if (items.Count == 0)
        {
            request.Add(ItemsRequiredMessage);
        }
        else if (items.Count > MaximumItems)
        {
            request.Add(TooManyItemsMessage);
        }

        List<ProductReorderSettingsItemRefusal> refusals = [];
        HashSet<long> seen = [];

        foreach (var item in items)
        {
            // An item that is not there is refused before anything reads a product id or a value out
            // of it, and it is refused once however many of them there are, because there is nothing
            // to tell two of them apart by.
            if (item is null)
            {
                if (!request.Contains(MissingItemMessage, StringComparer.Ordinal))
                {
                    request.Add(MissingItemMessage);
                }

                continue;
            }

            AddItemValueRefusals(item, refusals);

            // Refused rather than resolved in order: two items for one product are two different
            // statements about it, and applying the last one would be this policy choosing which of
            // them the operator meant.
            if (!seen.Add(item.ProductId))
            {
                refusals.Add(new(item.ProductId, DuplicateProductMessage));
            }
        }

        return new(request, refusals);
    }

    /// <summary>
    /// Everything one present item says about its own five values: that it carries the two values it
    /// read the product as, that it carries the two values to store, and that the pair is one
    /// <see cref="ProductRestockPolicy"/> accepts. It is beside <see cref="ValidateRequestShape"/>
    /// rather than inside its loop because these are the rules about one item's values, while the loop
    /// judges the request - its size, an item that is not there at all, and a product named twice.
    /// </summary>
    /// <param name="item">One submitted item that is present.</param>
    /// <param name="refusals">
    /// The batch's per-item refusals, appended to in the order the caller sent the items. One item may
    /// add more than one, because every refusal is reported rather than only the first.
    /// </param>
    private static void AddItemValueRefusals(
        ProductReorderSettingsItem item,
        List<ProductReorderSettingsItemRefusal> refusals)
    {
        // Refused rather than defaulted: the expected values are the whole concurrency token and the
        // new values are what is stored, so an absent one must not be read as zero.
        if (item.ExpectedLowStockThreshold is null || item.ExpectedRestockTo is null)
        {
            refusals.Add(new(item.ProductId, ExpectedValuesRequiredMessage));
        }

        if (item.LowStockThreshold is not { } lowStockThreshold || item.RestockTo is not { } restockTo)
        {
            refusals.Add(new(item.ProductId, ValuesRequiredMessage));
        }
        else if (ProductRestockPolicy.Validate(lowStockThreshold, restockTo) is { } refusal)
        {
            // The single-product rule, applied item by item, so a batch cannot store a pair the
            // product edit would refuse - and the caller reads the same sentence either way.
            refusals.Add(new(item.ProductId, refusal));
        }
    }

    /// <summary>
    /// The same request against the products the caller read <em>inside</em> the write-locked
    /// transaction: every item that names a product the batch cannot reach at all.
    /// </summary>
    /// <param name="lines">Every validated item, in the order the caller sent them.</param>
    /// <param name="stored">
    /// The facts for the products of the caller's own business that may be changed, by product id - a
    /// product the business does not have, one that is another business's and a retired one are all
    /// absent, which is what the central tenant query filters and the active-product rule produce
    /// together, and all three are refused by the same sentence.
    /// </param>
    public static BulkProductReorderSettingsRejection ValidateAgainstState(
        IReadOnlyList<ProductReorderSettingsLine> lines,
        IReadOnlyDictionary<long, ProductReorderSettingsFacts> stored)
    {
        ArgumentNullException.ThrowIfNull(lines);
        ArgumentNullException.ThrowIfNull(stored);

        return new(
            [],
            [.. lines
                .Where(line => !stored.ContainsKey(line.ProductId))
                .Select(line => new ProductReorderSettingsItemRefusal(
                    line.ProductId, UnavailableProductMessage))]);
    }

    /// <summary>
    /// Every item whose expected values are not the ones the product stores now, with the values it
    /// stores, in the order the caller sent them. An empty list is the only thing that lets the batch
    /// be written.
    ///
    /// <para>Both values are compared, not only the one an item changes: the two settings are one
    /// decision - Restock To is meaningful only against the threshold - so a client that read a stale
    /// threshold must not be allowed to write a target against it.</para>
    /// </summary>
    /// <param name="lines">Every validated item, in the order the caller sent them.</param>
    /// <param name="stored">
    /// The facts the write's own transaction read. An item naming a product that is absent is not a
    /// conflict: it is already refused by <see cref="ValidateAgainstState"/>, which runs first,
    /// because "the values changed" would be a statement about a product the caller cannot reach.
    /// </param>
    public static IReadOnlyList<ProductReorderSettingsConflict> Conflicts(
        IReadOnlyList<ProductReorderSettingsLine> lines,
        IReadOnlyDictionary<long, ProductReorderSettingsFacts> stored)
    {
        ArgumentNullException.ThrowIfNull(lines);
        ArgumentNullException.ThrowIfNull(stored);

        List<ProductReorderSettingsConflict> conflicts = [];

        foreach (var line in lines)
        {
            if (!stored.TryGetValue(line.ProductId, out var facts)) continue;

            if (line.ExpectedLowStockThreshold != facts.LowStockThreshold
                || line.ExpectedRestockTo != facts.RestockTo)
            {
                conflicts.Add(new(line.ProductId, facts.LowStockThreshold, facts.RestockTo));
            }
        }

        return conflicts;
    }

    /// <summary>
    /// Whether this item would change anything at all. An item that asks for the values the product
    /// already stores is left alone rather than rewritten, so its <c>UpdatedAt</c> does not move and
    /// the count a client is answered with is the number of products that really changed.
    /// </summary>
    public static bool IsChanged(ProductReorderSettingsLine line, ProductReorderSettingsFacts stored)
    {
        ArgumentNullException.ThrowIfNull(line);
        ArgumentNullException.ThrowIfNull(stored);

        return line.LowStockThreshold != stored.LowStockThreshold
            || line.RestockTo != stored.RestockTo;
    }
}
