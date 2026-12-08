#nullable enable

using Inventory.Domain.Products;
using Xunit;

namespace InventoryApi.Tests.Domain.Products;

/// <summary>
/// The rules of a reorder-settings batch (issue #1406): what a request may ask for, which product it
/// can reach, when it is refused because the stored values moved, and which items are written.
///
/// <para>The validity of one pair of settings is deliberately not retested here - it is
/// <see cref="ProductRestockPolicy"/>'s, covered by <see cref="ProductRestockPolicyTests"/>. What is
/// asserted is that a batch applies that rule to every item and reports its own sentences.</para>
/// </summary>
public class BulkProductReorderSettingsPolicyTests
{
    #region The request on its own

    [Fact]
    public void An_empty_request_names_no_product_to_change()
    {
        var rejection = BulkProductReorderSettingsPolicy.ValidateRequestShape([]);

        Assert.Equal([BulkProductReorderSettingsPolicy.ItemsRequiredMessage], rejection.Request);
        Assert.Empty(rejection.Items);
        Assert.False(rejection.IsEmpty);
    }

    [Fact]
    public void The_cap_itself_is_accepted_and_one_more_is_not()
    {
        var atTheCap = Items(BulkProductReorderSettingsPolicy.MaximumItems);
        var overTheCap = Items(BulkProductReorderSettingsPolicy.MaximumItems + 1);

        Assert.True(BulkProductReorderSettingsPolicy.ValidateRequestShape(atTheCap).IsEmpty);
        Assert.Equal(
            [BulkProductReorderSettingsPolicy.TooManyItemsMessage],
            BulkProductReorderSettingsPolicy.ValidateRequestShape(overTheCap).Request);
    }

    /// <summary>
    /// An item a caller sent as a missing value. It names no product, so it is a refusal about the
    /// request rather than one reported under an invented product id - and however many of them there
    /// are, the sentence is said once, because there is nothing to tell two of them apart by.
    /// </summary>
    [Fact]
    public void A_missing_item_is_refused_once_as_a_refusal_about_the_request()
    {
        var rejection = BulkProductReorderSettingsPolicy.ValidateRequestShape([null, Item(7), null]);

        Assert.Equal([BulkProductReorderSettingsPolicy.MissingItemMessage], rejection.Request);
        Assert.Empty(rejection.Items);
    }

    [Fact]
    public void A_product_named_twice_is_refused()
    {
        var rejection = BulkProductReorderSettingsPolicy.ValidateRequestShape(
            [Item(7), Item(8), Item(7, lowStockThreshold: 2, restockTo: 9)]);

        Assert.Equal(
            [new ProductReorderSettingsItemRefusal(7, BulkProductReorderSettingsPolicy.DuplicateProductMessage)],
            rejection.Items);
    }

    [Fact]
    public void An_item_that_omits_the_values_to_store_is_refused()
    {
        var rejection = BulkProductReorderSettingsPolicy.ValidateRequestShape(
            [new ProductReorderSettingsItem(7, 1, 2, null, 9), new ProductReorderSettingsItem(8, 1, 2, 3, null)]);

        Assert.Equal(
            [
                new ProductReorderSettingsItemRefusal(7, BulkProductReorderSettingsPolicy.ValuesRequiredMessage),
                new ProductReorderSettingsItemRefusal(8, BulkProductReorderSettingsPolicy.ValuesRequiredMessage),
            ],
            rejection.Items);
    }

    /// <summary>
    /// The expected values are the whole concurrency token, so an item that omits one is refused
    /// rather than read as "I read it as zero" - which is a value a product legitimately stores and
    /// would therefore pass the comparison by accident.
    /// </summary>
    [Fact]
    public void An_item_that_omits_an_expected_value_is_refused()
    {
        var rejection = BulkProductReorderSettingsPolicy.ValidateRequestShape(
            [new ProductReorderSettingsItem(7, null, 2, 3, 9), new ProductReorderSettingsItem(8, 1, null, 3, 9)]);

        Assert.Equal(
            [
                new ProductReorderSettingsItemRefusal(
                    7, BulkProductReorderSettingsPolicy.ExpectedValuesRequiredMessage),
                new ProductReorderSettingsItemRefusal(
                    8, BulkProductReorderSettingsPolicy.ExpectedValuesRequiredMessage),
            ],
            rejection.Items);
    }

    /// <summary>
    /// Every invalid item is named with <see cref="ProductRestockPolicy"/>'s own sentence - the same
    /// words the single-product create and edit answer - and every one of them is reported, not only
    /// the first.
    /// </summary>
    [Fact]
    public void Every_item_the_restock_rule_refuses_is_named_with_that_rules_sentence()
    {
        var rejection = BulkProductReorderSettingsPolicy.ValidateRequestShape(
        [
            Item(7, lowStockThreshold: -1, restockTo: 5),
            Item(8, lowStockThreshold: 0, restockTo: -2),
            Item(9, lowStockThreshold: 10, restockTo: 4),
            Item(10, lowStockThreshold: 4, restockTo: 4),
        ]);

        Assert.Equal(
            [
                new ProductReorderSettingsItemRefusal(
                    7, ProductRestockPolicy.NegativeLowStockThresholdMessage),
                new ProductReorderSettingsItemRefusal(8, ProductRestockPolicy.NegativeRestockToMessage),
                new ProductReorderSettingsItemRefusal(
                    9, ProductRestockPolicy.RestockToBelowThresholdMessage),
            ],
            rejection.Items);
    }

    /// <summary>Zero on both settings is a valid decision: nothing is ever reordered.</summary>
    [Fact]
    public void Zero_on_both_settings_is_accepted()
    {
        var rejection = BulkProductReorderSettingsPolicy.ValidateRequestShape(
            [Item(7, lowStockThreshold: 0, restockTo: 0)]);

        Assert.True(rejection.IsEmpty);
    }

    #endregion

    #region The request against the stored products

    /// <summary>
    /// The three ids a batch cannot reach are refused by one sentence: one this business does not
    /// have, one that is another business's and one of its own that is retired are all simply absent
    /// from what the write's transaction read, so a refusal cannot say whether the id exists
    /// elsewhere.
    /// </summary>
    [Fact]
    public void An_id_that_is_not_in_the_read_is_refused_without_saying_why()
    {
        var rejection = BulkProductReorderSettingsPolicy.ValidateAgainstState(
            [Line(7), Line(8), Line(9)],
            Stored(new ProductReorderSettingsFacts(8, 1, 2)));

        Assert.Equal(
            [
                new ProductReorderSettingsItemRefusal(
                    7, BulkProductReorderSettingsPolicy.UnavailableProductMessage),
                new ProductReorderSettingsItemRefusal(
                    9, BulkProductReorderSettingsPolicy.UnavailableProductMessage),
            ],
            rejection.Items);
        Assert.Empty(rejection.Request);
    }

    [Fact]
    public void Every_submitted_product_being_present_is_no_refusal_at_all()
    {
        var rejection = BulkProductReorderSettingsPolicy.ValidateAgainstState(
            [Line(7)], Stored(new ProductReorderSettingsFacts(7, 1, 2)));

        Assert.True(rejection.IsEmpty);
    }

    #endregion

    #region The expected values

    [Fact]
    public void Expected_values_that_match_the_stored_ones_are_no_conflict()
    {
        var conflicts = BulkProductReorderSettingsPolicy.Conflicts(
            [Line(7, expectedLowStockThreshold: 4, expectedRestockTo: 20)],
            Stored(new ProductReorderSettingsFacts(7, 4, 20)));

        Assert.Empty(conflicts);
    }

    /// <summary>
    /// Both values are compared, not only the one an item changes: the two settings are one decision,
    /// so a client that read a stale threshold must not be allowed to write a target against it. The
    /// conflict carries the values the product holds now, which is what makes "read them again"
    /// actionable.
    /// </summary>
    [Theory]
    [InlineData(4, 20, 5, 20)]
    [InlineData(4, 20, 4, 21)]
    [InlineData(4, 20, 5, 21)]
    public void Either_stored_value_having_moved_is_a_conflict_carrying_the_current_values(
        int expectedLowStockThreshold, int expectedRestockTo, int storedLowStockThreshold, int storedRestockTo)
    {
        var conflicts = BulkProductReorderSettingsPolicy.Conflicts(
            [Line(7, expectedLowStockThreshold, expectedRestockTo)],
            Stored(new ProductReorderSettingsFacts(7, storedLowStockThreshold, storedRestockTo)));

        Assert.Equal(
            [new ProductReorderSettingsConflict(7, storedLowStockThreshold, storedRestockTo)],
            conflicts);
    }

    [Fact]
    public void Every_conflicting_product_is_reported_in_the_order_it_was_sent()
    {
        var conflicts = BulkProductReorderSettingsPolicy.Conflicts(
            [Line(9, 1, 1), Line(7, 1, 1), Line(8, 1, 1)],
            Stored(
                new ProductReorderSettingsFacts(7, 1, 1),
                new ProductReorderSettingsFacts(8, 2, 2),
                new ProductReorderSettingsFacts(9, 3, 3)));

        Assert.Equal(
            [
                new ProductReorderSettingsConflict(9, 3, 3),
                new ProductReorderSettingsConflict(8, 2, 2),
            ],
            conflicts);
    }

    /// <summary>
    /// A product the batch cannot reach is not a conflict: it is refused as unavailable first, and
    /// "the values changed" would be a statement about a product the caller cannot see.
    /// </summary>
    [Fact]
    public void An_absent_product_is_no_conflict()
    {
        var conflicts = BulkProductReorderSettingsPolicy.Conflicts([Line(7)], Stored());

        Assert.Empty(conflicts);
    }

    #endregion

    #region Which items are written

    [Fact]
    public void An_item_asking_for_the_values_the_product_already_stores_changes_nothing()
    {
        Assert.False(BulkProductReorderSettingsPolicy.IsChanged(
            Line(7, lowStockThreshold: 4, restockTo: 20),
            new ProductReorderSettingsFacts(7, 4, 20)));
    }

    [Theory]
    [InlineData(4, 20, 5, 20)]
    [InlineData(4, 20, 4, 21)]
    public void A_difference_in_either_setting_is_a_change(
        int storedLowStockThreshold, int storedRestockTo, int lowStockThreshold, int restockTo)
    {
        Assert.True(BulkProductReorderSettingsPolicy.IsChanged(
            Line(7, lowStockThreshold: lowStockThreshold, restockTo: restockTo),
            new ProductReorderSettingsFacts(7, storedLowStockThreshold, storedRestockTo)));
    }

    #endregion

    private static ProductReorderSettingsItem Item(
        long productId, int lowStockThreshold = 1, int restockTo = 1) =>
        new(productId, 0, 0, lowStockThreshold, restockTo);

    private static IReadOnlyList<ProductReorderSettingsItem?> Items(int count) =>
        [.. Enumerable.Range(1, count).Select(id => Item(id))];

    private static ProductReorderSettingsLine Line(
        long productId,
        int expectedLowStockThreshold = 0,
        int expectedRestockTo = 0,
        int lowStockThreshold = 1,
        int restockTo = 1) =>
        new(productId, expectedLowStockThreshold, expectedRestockTo, lowStockThreshold, restockTo);

    private static IReadOnlyDictionary<long, ProductReorderSettingsFacts> Stored(
        params ProductReorderSettingsFacts[] facts) =>
        facts.ToDictionary(fact => fact.ProductId);
}
