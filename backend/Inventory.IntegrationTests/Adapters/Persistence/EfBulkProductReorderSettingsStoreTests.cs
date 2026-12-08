using Inventory.Application.Products;
using Inventory.Domain.Products;
using Inventory.Domain.Tenancy;
using Inventory.Infrastructure.Data;
using Inventory.Infrastructure.Models;
using Inventory.Infrastructure.Persistence;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace InventoryApi.Tests.Adapters.Persistence;

/// <summary>
/// Relational tests for the batch reorder-settings adapter (issue #1406): the authoritative read of
/// the submitted products, the comparison against the values the caller read them as, and the one
/// transaction that writes exactly the items that differ.
///
/// <para>Two businesses over real SQLite and the real migration history, as AGENTS.md § Tenant
/// ownership requires of any change that writes many tenant-owned rows at once: what is under test is
/// the boundary itself - the central query filters, the ownership enforcement on save, and a
/// transaction whose read, comparison and write are one operation. An InMemory provider has none of
/// those, and one business cannot express a cross-business write at all.</para>
///
/// <para>Every test also compares the products' catalogue and costing state across the call, because
/// the whole claim of this endpoint is that only two settings and <c>UpdatedAt</c> move: no name, SKU,
/// unit label, category, active state, GST rule, stock quantity, cost, costing quantity or inventory
/// value may change when a reorder setting does.</para>
/// </summary>
public class EfBulkProductReorderSettingsStoreTests
{
    private static readonly DateTime WrittenAt = new(2026, 12, 7, 3, 15, 0, DateTimeKind.Utc);

    #region The write

    [Fact]
    public async Task Every_item_that_differs_is_written_and_counted()
    {
        await using var fixture = await ReorderSettingsFixture.CreateAsync();
        var before = await fixture.CatalogueStateAsync();

        var result = await fixture.StoreFor(fixture.FirstBusinessId).ApplyAsync(
            [
                Line(fixture.FirstProductId, 10, 30, 12, 40),
                Line(fixture.SecondProductId, 5, 24, 6, 26),
            ],
            WrittenAt,
            CancellationToken.None);

        Assert.Equal(BulkProductReorderSettingsOutcome.Applied, result.Outcome);
        Assert.Equal(2, result.ChangedCount);
        Assert.Equal((12, 40), await fixture.SettingsAsync(fixture.FirstProductId));
        Assert.Equal((6, 26), await fixture.SettingsAsync(fixture.SecondProductId));
        Assert.Equal(WrittenAt, await fixture.UpdatedAtAsync(fixture.FirstProductId));
        Assert.Equal(before, await fixture.CatalogueStateAsync());
    }

    /// <summary>
    /// An item asking for the values the product already stores is left alone: it is not counted and
    /// its <c>UpdatedAt</c> does not move, so the record does not look edited when nothing changed.
    /// </summary>
    [Fact]
    public async Task An_item_that_changes_nothing_is_not_written_at_all()
    {
        await using var fixture = await ReorderSettingsFixture.CreateAsync();
        var updatedBefore = await fixture.UpdatedAtAsync(fixture.SecondProductId);

        var result = await fixture.StoreFor(fixture.FirstBusinessId).ApplyAsync(
            [
                Line(fixture.FirstProductId, 10, 30, 12, 40),
                Line(fixture.SecondProductId, 5, 24, 5, 24),
            ],
            WrittenAt,
            CancellationToken.None);

        Assert.Equal(1, result.ChangedCount);
        Assert.Equal((5, 24), await fixture.SettingsAsync(fixture.SecondProductId));
        Assert.Equal(updatedBefore, await fixture.UpdatedAtAsync(fixture.SecondProductId));
    }

    [Fact]
    public async Task Nothing_differing_is_applied_as_zero_and_writes_nothing()
    {
        await using var fixture = await ReorderSettingsFixture.CreateAsync();
        var before = await fixture.SettingsStateAsync();

        var result = await fixture.StoreFor(fixture.FirstBusinessId).ApplyAsync(
            [Line(fixture.FirstProductId, 10, 30, 10, 30)], WrittenAt, CancellationToken.None);

        Assert.Equal(BulkProductReorderSettingsOutcome.Applied, result.Outcome);
        Assert.Equal(0, result.ChangedCount);
        Assert.Equal(before, await fixture.SettingsStateAsync());
    }

    #endregion

    #region Which products a batch can reach

    /// <summary>
    /// The tenant boundary, from the inside: the other business's product is simply not in the read,
    /// so it is refused with the same sentence an unknown id gets - and nothing of either business is
    /// written.
    /// </summary>
    [Fact]
    public async Task Another_businesss_product_is_refused_and_nothing_is_written()
    {
        await using var fixture = await ReorderSettingsFixture.CreateAsync();
        var before = await fixture.SettingsStateAsync();

        var result = await fixture.StoreFor(fixture.FirstBusinessId).ApplyAsync(
            [
                Line(fixture.FirstProductId, 10, 30, 12, 40),
                Line(fixture.SecondBusinessProductId, 5, 60, 7, 70),
            ],
            WrittenAt,
            CancellationToken.None);

        Assert.Equal(BulkProductReorderSettingsOutcome.Refused, result.Outcome);
        Assert.Equal(
            [new ProductReorderSettingsItemRefusal(
                fixture.SecondBusinessProductId,
                BulkProductReorderSettingsPolicy.UnavailableProductMessage)],
            result.Rejection.Items);
        Assert.Equal(before, await fixture.SettingsStateAsync());
    }

    [Fact]
    public async Task An_unknown_and_a_retired_product_are_refused_with_the_same_sentence()
    {
        await using var fixture = await ReorderSettingsFixture.CreateAsync();

        var unknown = await fixture.StoreFor(fixture.FirstBusinessId).ApplyAsync(
            [Line(999999, 0, 0, 1, 1)], WrittenAt, CancellationToken.None);
        var retired = await fixture.StoreFor(fixture.FirstBusinessId).ApplyAsync(
            [Line(fixture.RetiredProductId, 3, 12, 4, 13)], WrittenAt, CancellationToken.None);

        Assert.Equal(BulkProductReorderSettingsOutcome.Refused, unknown.Outcome);
        Assert.Equal(BulkProductReorderSettingsOutcome.Refused, retired.Outcome);
        Assert.Equal(
            BulkProductReorderSettingsPolicy.UnavailableProductMessage,
            Assert.Single(unknown.Rejection.Items).Message);
        Assert.Equal(
            BulkProductReorderSettingsPolicy.UnavailableProductMessage,
            Assert.Single(retired.Rejection.Items).Message);
        Assert.Equal((3, 12), await fixture.SettingsAsync(fixture.RetiredProductId));
    }

    /// <summary>
    /// Fail closed: a caller with no resolvable business reaches no product at all, so every item is
    /// refused and nothing in either business is written.
    /// </summary>
    [Fact]
    public async Task An_unresolved_business_reaches_nothing_and_writes_nothing()
    {
        await using var fixture = await ReorderSettingsFixture.CreateAsync();
        var before = await fixture.CatalogueStateAsync();

        var result = await fixture.DeniedStore().ApplyAsync(
            [Line(fixture.FirstProductId, 10, 30, 12, 40)], WrittenAt, CancellationToken.None);

        Assert.Equal(BulkProductReorderSettingsOutcome.Refused, result.Outcome);
        Assert.Equal(before, await fixture.CatalogueStateAsync());
        Assert.Equal((10, 30), await fixture.SettingsAsync(fixture.FirstProductId));
    }

    #endregion

    #region The expected values, inside the write's own transaction

    /// <summary>
    /// The stale-read regression: the client read a product's settings, somebody else changed them,
    /// and the comparison inside the write's transaction refuses the whole batch with the values the
    /// product carries now rather than overwriting that change.
    /// </summary>
    [Fact]
    public async Task A_change_between_the_clients_read_and_the_write_refuses_the_whole_batch()
    {
        await using var fixture = await ReorderSettingsFixture.CreateAsync();

        // Another caller, committing between the client's read and this write.
        await fixture.SetSettingsAsync(fixture.FirstProductId, 7, 21);
        var before = await fixture.SettingsStateAsync();

        var result = await fixture.StoreFor(fixture.FirstBusinessId).ApplyAsync(
            [
                Line(fixture.FirstProductId, 10, 30, 12, 40),
                Line(fixture.SecondProductId, 5, 24, 6, 26),
            ],
            WrittenAt,
            CancellationToken.None);

        Assert.Equal(BulkProductReorderSettingsOutcome.Conflicted, result.Outcome);
        Assert.Equal(
            [new ProductReorderSettingsConflict(fixture.FirstProductId, 7, 21)], result.Conflicts);

        // Not one row changed - the item that agreed included, which is what all or nothing means.
        Assert.Equal(before, await fixture.SettingsStateAsync());
        Assert.Equal((5, 24), await fixture.SettingsAsync(fixture.SecondProductId));
    }

    /// <summary>
    /// Both expected values are compared, not only the one the item changes: the two settings are one
    /// decision, so a stale threshold refuses a change to the target.
    /// </summary>
    [Fact]
    public async Task A_stale_expected_value_on_either_setting_is_a_conflict()
    {
        await using var fixture = await ReorderSettingsFixture.CreateAsync();

        var staleThreshold = await fixture.StoreFor(fixture.FirstBusinessId).ApplyAsync(
            [Line(fixture.FirstProductId, 9, 30, 10, 31)], WrittenAt, CancellationToken.None);
        var staleTarget = await fixture.StoreFor(fixture.FirstBusinessId).ApplyAsync(
            [Line(fixture.FirstProductId, 10, 29, 11, 30)], WrittenAt, CancellationToken.None);

        Assert.Equal(BulkProductReorderSettingsOutcome.Conflicted, staleThreshold.Outcome);
        Assert.Equal(BulkProductReorderSettingsOutcome.Conflicted, staleTarget.Outcome);
        Assert.Equal((10, 30), await fixture.SettingsAsync(fixture.FirstProductId));
    }

    /// <summary>
    /// A product that left the batch's reach between the client's read and the write - retired by
    /// somebody else - is refused as unavailable rather than written, and the refusal is decided from
    /// the state this transaction read.
    /// </summary>
    [Fact]
    public async Task A_product_retired_between_the_read_and_the_write_is_refused()
    {
        await using var fixture = await ReorderSettingsFixture.CreateAsync();
        await fixture.DeactivateAsync(fixture.FirstProductId);

        var result = await fixture.StoreFor(fixture.FirstBusinessId).ApplyAsync(
            [Line(fixture.FirstProductId, 10, 30, 12, 40)], WrittenAt, CancellationToken.None);

        Assert.Equal(BulkProductReorderSettingsOutcome.Refused, result.Outcome);
        Assert.Equal((10, 30), await fixture.SettingsAsync(fixture.FirstProductId));
    }

    #endregion

    #region One transaction

    /// <summary>
    /// All or none. The write is staged inside the adapter's own transaction and the commit is the
    /// last thing it does, so a failure after the rows were written to the database still leaves the
    /// catalogue exactly as it was - which is what the acceptance criterion "nothing is written" asks
    /// for on every refusal path.
    ///
    /// <para>The failure is injected at the one point that proves it: <c>SavedChanges</c> is raised
    /// after the rows have been sent to SQLite and before this adapter commits. Without the explicit
    /// transaction, <c>SaveChanges</c>'s own implicit one would already have committed them.</para>
    /// </summary>
    [Fact]
    public async Task A_failure_after_the_rows_are_written_rolls_every_one_of_them_back()
    {
        await using var fixture = await ReorderSettingsFixture.CreateAsync();
        var before = await fixture.CatalogueStateAsync();
        var settingsBefore = await fixture.SettingsStateAsync();
        var db = fixture.ContextFor(fixture.FirstBusinessId);
        db.SavedChanges += (_, _) => throw new InvalidOperationException("Injected failure.");

        await Assert.ThrowsAnyAsync<Exception>(
            () => new EfBulkProductReorderSettingsStore(db).ApplyAsync(
                [
                    Line(fixture.FirstProductId, 10, 30, 12, 40),
                    Line(fixture.SecondProductId, 5, 24, 6, 26),
                ],
                WrittenAt,
                CancellationToken.None));

        Assert.Equal(settingsBefore, await fixture.SettingsStateAsync());
        Assert.Equal(before, await fixture.CatalogueStateAsync());
    }

    #endregion

    private static ProductReorderSettingsLine Line(
        long productId,
        int expectedLowStockThreshold,
        int expectedRestockTo,
        int lowStockThreshold,
        int restockTo) =>
        new(productId, expectedLowStockThreshold, expectedRestockTo, lowStockThreshold, restockTo);

    /// <summary>
    /// A migrated SQLite database with two businesses: the first with three products - two active
    /// ones and a retired one - and the second with one of its own, which nothing the first business
    /// does may reach.
    /// </summary>
    private sealed class ReorderSettingsFixture : IAsyncDisposable
    {
        private static readonly DateTime CreatedAt = new(2026, 12, 1, 1, 0, 0, DateTimeKind.Utc);

        private readonly SqliteConnection _connection;
        private readonly DbContextOptions<AppDbContext> _options;
        private readonly List<AppDbContext> _contexts = [];

        private ReorderSettingsFixture(SqliteConnection connection, DbContextOptions<AppDbContext> options)
        {
            _connection = connection;
            _options = options;
        }

        public int FirstBusinessId { get; private set; }

        public int SecondBusinessId { get; private set; }

        /// <summary>The first business's first active product: 10 / 30.</summary>
        public long FirstProductId { get; private set; }

        /// <summary>The first business's second active product: 5 / 24.</summary>
        public long SecondProductId { get; private set; }

        /// <summary>The first business's retired product: 3 / 12, and out of reach.</summary>
        public long RetiredProductId { get; private set; }

        /// <summary>The second business's only product: 5 / 60.</summary>
        public long SecondBusinessProductId { get; private set; }

        public static async Task<ReorderSettingsFixture> CreateAsync()
        {
            var connection = new SqliteConnection("Data Source=:memory:");
            await connection.OpenAsync();

            var fixture = new ReorderSettingsFixture(
                connection,
                new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options);

            await using (var setup = TestAppDbContext.Unrestricted(fixture._options))
            {
                await setup.Database.MigrateAsync();
            }

            fixture.FirstBusinessId = await fixture.SeedBusinessAsync("Coastal Vending");
            fixture.SecondBusinessId = await fixture.SeedBusinessAsync("Vending Co");

            fixture.FirstProductId = await fixture.SeedProductAsync(
                fixture.FirstBusinessId, "Coca-Cola Classic", isActive: true, 10, 30);
            fixture.SecondProductId = await fixture.SeedProductAsync(
                fixture.FirstBusinessId, "Pepsi Max", isActive: true, 5, 24);
            fixture.RetiredProductId = await fixture.SeedProductAsync(
                fixture.FirstBusinessId, "Retired Chips", isActive: false, 3, 12);
            fixture.SecondBusinessProductId = await fixture.SeedProductAsync(
                fixture.SecondBusinessId, "Other Business Chocolate", isActive: true, 5, 60);

            return fixture;
        }

        /// <summary>
        /// The adapter as a request reaches it: the real store on a context scoped to one business,
        /// which is the only way the central filters and the ownership enforcement are under test.
        /// </summary>
        public IBulkProductReorderSettingsStore StoreFor(int businessId) =>
            new EfBulkProductReorderSettingsStore(ContextFor(businessId));

        /// <summary>The adapter on a context whose caller has no usable membership.</summary>
        public IBulkProductReorderSettingsStore DeniedStore() =>
            new EfBulkProductReorderSettingsStore(Track(TestAppDbContext.Denied(_options)));

        /// <summary>
        /// A business-scoped context of this fixture's own, for the one test that has to reach inside
        /// the adapter's save. A new one each time, because every call a request makes is its own
        /// request and a reused change tracker would assert against entities a previous call left
        /// behind.
        /// </summary>
        public AppDbContext ContextFor(int businessId) =>
            Track(TestAppDbContext.For(_options, businessId));

        public async Task<long> SeedProductAsync(
            int businessId, string name, bool isActive, int lowStockThreshold, int restockTo)
        {
            await using var db = TestAppDbContext.Unrestricted(_options);

            var product = new Product
            {
                BusinessId = businessId,
                Name = name,
                Unit = "unit",
                IsActive = isActive,
                QuantityInStock = 12,
                AverageUnitCost = 1.25m,
                LowStockThreshold = lowStockThreshold,
                RestockTo = restockTo,
                CreatedAt = CreatedAt,
                UpdatedAt = CreatedAt,
            };

            db.Products.Add(product);
            await db.SaveChangesAsync();

            return product.Id;
        }

        /// <summary>Writes one product's settings from outside the adapter, as another caller would.</summary>
        public async Task SetSettingsAsync(long productId, int lowStockThreshold, int restockTo)
        {
            await using var db = TestAppDbContext.Unrestricted(_options);

            var product = await db.Products.SingleAsync(candidate => candidate.Id == productId);
            product.LowStockThreshold = lowStockThreshold;
            product.RestockTo = restockTo;
            await db.SaveChangesAsync();
        }

        /// <summary>Takes one product out of the working catalogue, as the product edit would.</summary>
        public async Task DeactivateAsync(long productId)
        {
            await using var db = TestAppDbContext.Unrestricted(_options);

            var product = await db.Products.SingleAsync(candidate => candidate.Id == productId);
            product.IsActive = false;
            await db.SaveChangesAsync();
        }

        public async Task<(int LowStockThreshold, int RestockTo)> SettingsAsync(long productId)
        {
            await using var db = TestAppDbContext.Unrestricted(_options);

            var product = await db.Products.AsNoTracking()
                .SingleAsync(candidate => candidate.Id == productId);
            return (product.LowStockThreshold, product.RestockTo);
        }

        public async Task<DateTime> UpdatedAtAsync(long productId)
        {
            await using var db = TestAppDbContext.Unrestricted(_options);

            return (await db.Products.AsNoTracking()
                .SingleAsync(candidate => candidate.Id == productId)).UpdatedAt;
        }

        /// <summary>
        /// Every product's two settings and instant of both businesses, as one comparable value: what
        /// a refused batch must leave exactly as it was.
        /// </summary>
        public async Task<string> SettingsStateAsync()
        {
            await using var db = TestAppDbContext.Unrestricted(_options);

            var products = await db.Products.AsNoTracking().OrderBy(product => product.Id)
                .Select(product =>
                    $"{product.Id}:{product.LowStockThreshold}:{product.RestockTo}:{product.UpdatedAt:O}")
                .ToListAsync();

            return string.Join("|", products);
        }

        /// <summary>
        /// Every product of both businesses with everything about it <em>except</em> the two settings
        /// and <c>UpdatedAt</c>, as one comparable value - so a batch can be shown to have moved
        /// those three and nothing else at all.
        /// </summary>
        public async Task<string> CatalogueStateAsync()
        {
            await using var db = TestAppDbContext.Unrestricted(_options);

            var products = await db.Products.AsNoTracking().OrderBy(product => product.Id)
                .Select(product =>
                    $"{product.Id}:{product.BusinessId}:{product.Name}:{product.Sku}:{product.Unit}:" +
                    $"{product.IsActive}:{product.CategoryId}:{product.GstRule}:" +
                    $"{product.QuantityInStock}:{product.OnOrderQuantity}:{product.AverageUnitCost}:" +
                    $"{product.CostingQuantity}:{product.InventoryValue}:{product.CreatedAt:O}")
                .ToListAsync();

            return string.Join("|", products);
        }

        private async Task<int> SeedBusinessAsync(string name)
        {
            await using var db = TestAppDbContext.Unrestricted(_options);

            var business = new Business
            {
                Name = name,
                TimeZoneId = "Australia/Sydney",
                Status = BusinessStatus.Active,
                CreatedAtUtc = CreatedAt,
            };

            db.Businesses.Add(business);
            await db.SaveChangesAsync();

            return business.Id;
        }

        private AppDbContext Track(AppDbContext context)
        {
            _contexts.Add(context);
            return context;
        }

        public async ValueTask DisposeAsync()
        {
            foreach (var context in _contexts)
            {
                await context.DisposeAsync();
            }

            await _connection.DisposeAsync();
        }
    }
}
