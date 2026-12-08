#nullable enable

using Inventory.Application.Products;
using Inventory.Domain.Products;
using InventoryApi.Tests.Application.Time;
using Xunit;

namespace InventoryApi.Tests.Application.Products;

/// <summary>
/// The use case behind the batch reorder-settings change (issue #1406), without ASP.NET Core or EF
/// Core: what it refuses before the database is reached at all, what it hands the port, and what it
/// reports back.
///
/// <para>The relational half - the <c>BEGIN IMMEDIATE</c> transaction whose read, comparison and
/// write are one operation, the rollback, and the tenant boundary - is
/// <c>EfBulkProductReorderSettingsStoreTests</c>'s, and the contract over the wire is
/// <c>BulkProductReorderSettingsApiTests</c>'s.</para>
/// </summary>
public class BulkProductReorderSettingsUseCaseTests
{
    private static readonly DateTime Now = new(2026, 12, 7, 2, 30, 0, DateTimeKind.Utc);

    [Fact]
    public async Task Every_item_that_differs_is_written_and_counted()
    {
        var store = new FakeBulkProductReorderSettingsStore(
            new ProductReorderSettingsFacts(7, 4, 20),
            new ProductReorderSettingsFacts(8, 1, 5));

        var result = await UseCase(store).Handle(Request(
            new ProductReorderSettingsItem(7, 4, 20, 6, 30),
            new ProductReorderSettingsItem(8, 1, 5, 2, 9)));

        Assert.Equal(BulkProductReorderSettingsOutcome.Applied, result.Outcome);
        Assert.Equal(2, result.ChangedCount);
        Assert.Equal(new ProductReorderSettingsFacts(7, 6, 30), store.Stored[7]);
        Assert.Equal(new ProductReorderSettingsFacts(8, 2, 9), store.Stored[8]);
    }

    /// <summary>
    /// An item that asks for what the product already stores is accepted and not written, so the
    /// count a client reads is the number of products that really changed.
    /// </summary>
    [Fact]
    public async Task An_item_that_changes_nothing_is_accepted_and_not_counted()
    {
        var store = new FakeBulkProductReorderSettingsStore(
            new ProductReorderSettingsFacts(7, 4, 20),
            new ProductReorderSettingsFacts(8, 1, 5));

        var result = await UseCase(store).Handle(Request(
            new ProductReorderSettingsItem(7, 4, 20, 4, 20),
            new ProductReorderSettingsItem(8, 1, 5, 2, 9)));

        Assert.Equal(BulkProductReorderSettingsOutcome.Applied, result.Outcome);
        Assert.Equal(1, result.ChangedCount);
    }

    [Fact]
    public async Task The_instant_handed_to_the_port_is_the_application_clocks()
    {
        var store = new FakeBulkProductReorderSettingsStore(new ProductReorderSettingsFacts(7, 4, 20));

        await UseCase(store).Handle(Request(new ProductReorderSettingsItem(7, 4, 20, 5, 21)));

        Assert.Equal(Now, store.LastUpdatedAtUtc);
    }

    /// <summary>
    /// A malformed request never reaches the port at all: it must not make every other caller wait on
    /// the write lock, and it must write nothing. Every shape is asserted in one test because what is
    /// under test is the same claim about each of them.
    /// </summary>
    [Fact]
    public async Task A_refused_request_never_reaches_the_port()
    {
        SetBulkProductReorderSettingsRequest[] malformed =
        [
            // A body with no items at all, and an empty list: neither names a product to change.
            new(null),
            Request(),
            // An item that is not there.
            new([null]),
            // An item that omits a value, and one the restock rule refuses.
            Request(new ProductReorderSettingsItem(7, 4, null, 5, 21)),
            Request(new ProductReorderSettingsItem(7, 4, 20, null, 21)),
            Request(new ProductReorderSettingsItem(7, 4, 20, 9, 4)),
            // One product named twice.
            Request(
                new ProductReorderSettingsItem(7, 4, 20, 5, 21),
                new ProductReorderSettingsItem(7, 4, 20, 6, 22)),
        ];

        foreach (var request in malformed)
        {
            var store = new FakeBulkProductReorderSettingsStore(new ProductReorderSettingsFacts(7, 4, 20));

            var result = await UseCase(store).Handle(request);

            Assert.Equal(BulkProductReorderSettingsOutcome.Refused, result.Outcome);
            Assert.Equal(0, result.ChangedCount);
            Assert.Equal(0, store.CallCount);
            Assert.Equal(new ProductReorderSettingsFacts(7, 4, 20), store.Stored[7]);
            Assert.False(result.Rejection.IsEmpty);
        }
    }

    /// <summary>
    /// More than the cap is refused before the port, which is what keeps the work one request can ask
    /// for inside the write lock bounded.
    /// </summary>
    [Fact]
    public async Task More_than_the_cap_never_reaches_the_port()
    {
        var store = new FakeBulkProductReorderSettingsStore();
        var items = Enumerable.Range(1, BulkProductReorderSettingsPolicy.MaximumItems + 1)
            .Select(id => new ProductReorderSettingsItem(id, 0, 0, 1, 1))
            .ToArray();

        var result = await UseCase(store).Handle(Request(items));

        Assert.Equal(BulkProductReorderSettingsOutcome.Refused, result.Outcome);
        Assert.Equal(
            [BulkProductReorderSettingsPolicy.TooManyItemsMessage], result.Rejection.Request);
        Assert.Equal(0, store.CallCount);
    }

    [Fact]
    public async Task Every_refused_item_is_reported_with_its_own_sentence()
    {
        var store = new FakeBulkProductReorderSettingsStore();

        var result = await UseCase(store).Handle(Request(
            new ProductReorderSettingsItem(7, 4, 20, -1, 20),
            new ProductReorderSettingsItem(8, 1, 5, 9, 4)));

        Assert.Equal(
            [
                new ProductReorderSettingsItemRefusal(
                    7, ProductRestockPolicy.NegativeLowStockThresholdMessage),
                new ProductReorderSettingsItemRefusal(
                    8, ProductRestockPolicy.RestockToBelowThresholdMessage),
            ],
            result.Rejection.Items);
    }

    /// <summary>
    /// A product the batch cannot reach - the port's answer for an unknown id, another business's and
    /// a retired one alike - refuses the whole batch, and the valid item beside it is not written.
    /// </summary>
    [Fact]
    public async Task An_unavailable_product_refuses_the_whole_batch()
    {
        var store = new FakeBulkProductReorderSettingsStore(new ProductReorderSettingsFacts(7, 4, 20));

        var result = await UseCase(store).Handle(Request(
            new ProductReorderSettingsItem(7, 4, 20, 5, 21),
            new ProductReorderSettingsItem(8, 1, 5, 2, 9)));

        Assert.Equal(BulkProductReorderSettingsOutcome.Refused, result.Outcome);
        Assert.Equal(
            [new ProductReorderSettingsItemRefusal(
                8, BulkProductReorderSettingsPolicy.UnavailableProductMessage)],
            result.Rejection.Items);
        Assert.Equal(new ProductReorderSettingsFacts(7, 4, 20), store.Stored[7]);
    }

    /// <summary>
    /// The stale-read regression at this layer: the stored values move after the client read them,
    /// and the batch is refused with the conflicting product's current values rather than
    /// overwriting somebody else's change. Nothing is written, the item that agreed included.
    /// </summary>
    [Fact]
    public async Task A_change_between_the_clients_read_and_the_write_refuses_the_whole_batch()
    {
        var store = new FakeBulkProductReorderSettingsStore(
            new ProductReorderSettingsFacts(7, 4, 20),
            new ProductReorderSettingsFacts(8, 1, 5));
        store.BeforeRead = () => store.SetStored(7, lowStockThreshold: 9, restockTo: 25);

        var result = await UseCase(store).Handle(Request(
            new ProductReorderSettingsItem(7, 4, 20, 5, 21),
            new ProductReorderSettingsItem(8, 1, 5, 2, 9)));

        Assert.Equal(BulkProductReorderSettingsOutcome.Conflicted, result.Outcome);
        Assert.Equal(0, result.ChangedCount);
        Assert.Equal([new ProductReorderSettingsConflict(7, 9, 25)], result.Conflicts);
        Assert.Equal(new ProductReorderSettingsFacts(7, 9, 25), store.Stored[7]);
        Assert.Equal(new ProductReorderSettingsFacts(8, 1, 5), store.Stored[8]);
    }

    /// <summary>
    /// A product retired between the client's read and the write is refused as unavailable, not
    /// written - the same answer an unknown id gets, decided from the state the write itself read.
    /// </summary>
    [Fact]
    public async Task A_product_retired_between_the_read_and_the_write_is_refused()
    {
        var store = new FakeBulkProductReorderSettingsStore(new ProductReorderSettingsFacts(7, 4, 20));
        store.BeforeRead = () => store.Remove(7);

        var result = await UseCase(store).Handle(
            Request(new ProductReorderSettingsItem(7, 4, 20, 5, 21)));

        Assert.Equal(BulkProductReorderSettingsOutcome.Refused, result.Outcome);
        Assert.Equal(
            [new ProductReorderSettingsItemRefusal(
                7, BulkProductReorderSettingsPolicy.UnavailableProductMessage)],
            result.Rejection.Items);
    }

    [Fact]
    public async Task A_null_request_is_a_programming_error_rather_than_a_refusal()
    {
        var useCase = UseCase(new FakeBulkProductReorderSettingsStore());

        await Assert.ThrowsAsync<ArgumentNullException>(() => useCase.Handle(null!));
    }

    private static SetBulkProductReorderSettings UseCase(FakeBulkProductReorderSettingsStore store) =>
        new(store, new FakeClock(Now));

    private static SetBulkProductReorderSettingsRequest Request(
        params ProductReorderSettingsItem[] items) => new(items);
}
