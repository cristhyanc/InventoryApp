using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;
using Inventory.Domain.Products;
using Inventory.Infrastructure.Data;
using InventoryApi.Auth.E2ETesting;
using InventoryApi.Tests.Auth;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace InventoryApi.Tests.Controllers;

/// <summary>
/// The batch change of Low Stock Threshold and Restock To over the real HTTP pipeline (issue #1406):
/// a genuine JSON body, the framework's own model binding, authentication, the
/// <c>Inventory.Operate</c> capability policy, <c>BusinessScopeMiddleware</c>, the controller, the EF
/// adapter and relational SQLite with the real migration history.
///
/// <para>It is hosted rather than called in process for the reason
/// <see cref="BulkProductGstRuleApiTests"/> is: the whole claim of this endpoint is about which rows
/// it can reach and what it leaves alone, and both synthetic E2E businesses are needed to show that
/// one business's batch cannot name the other's product - without a hand-written business id
/// anywhere.</para>
///
/// <para>Every request is compared against the rest of each product's record, because the claim is
/// that only two settings and <c>UpdatedAt</c> move: no name, unit label, category, active state, GST
/// rule, price tracking, stock quantity, cost or valuation may change when a reorder setting
/// does.</para>
///
/// <para>The capability, support-session and role-preview refusals belong with the agreed matrices
/// and are asserted there - <c>CapabilityAuthorizationApiTests</c> (including the caller whose
/// business does not resolve), <c>SupportSessionRequestApiTests</c> and <c>RolePreviewApiTests</c> -
/// because the E2E host's two actors are both Owners and a role without the capability cannot be
/// expressed in this fixture.</para>
/// </summary>
public sealed class BulkProductReorderSettingsApiTests
    : IClassFixture<BulkProductReorderSettingsApiTests.ApiFactory>
{
    private const string Uri = "/api/products/reorder-settings/bulk";

    private readonly ApiFactory _factory;

    public BulkProductReorderSettingsApiTests(ApiFactory factory) => _factory = factory;

    [Fact]
    public async Task An_unauthenticated_caller_does_not_reach_the_endpoint()
    {
        var anonymous = _factory.CreateClient();

        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.PostAsync(Uri, Json("{}"))).StatusCode);
    }

    /// <summary>
    /// The success path the issue describes: several products in one confirmed step, some of them
    /// already holding the values submitted. Only the ones that differ are written, which is what the
    /// changed count reports and what <c>UpdatedAt</c> shows.
    /// </summary>
    [Fact]
    public async Task A_batch_changes_only_the_items_whose_values_differ()
    {
        await _factory.ResetAsync();
        var reorder = await _factory.ProductIdAsync(E2ETestFixture.ReorderProductName);
        var correction = await _factory.ProductIdAsync(E2ETestFixture.CorrectionProductName);
        var before = await _factory.CatalogueStateAsync();
        var updatedBefore = await _factory.UpdatedAtAsync(correction);

        var response = await _factory.BusinessA().PostAsync(Uri, Json($$"""
        {"items":[
          {"productId":{{reorder}},"expectedLowStockThreshold":10,"expectedRestockTo":30,
           "lowStockThreshold":12,"restockTo":40},
          {"productId":{{correction}},"expectedLowStockThreshold":5,"expectedRestockTo":24,
           "lowStockThreshold":5,"restockTo":24}
        ]}
        """));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal(1, body.RootElement.GetProperty("changedCount").GetInt32());

        Assert.Equal((12, 40), await _factory.ReorderSettingsAsync(reorder));
        Assert.Equal((5, 24), await _factory.ReorderSettingsAsync(correction));

        // The unchanged item was not written at all: its UpdatedAt is the one it had.
        Assert.Equal(updatedBefore, await _factory.UpdatedAtAsync(correction));
        Assert.True(
            await _factory.UpdatedAtAsync(reorder) > updatedBefore,
            "The changed product's UpdatedAt must move.");

        // Everything else about every product of both businesses is untouched.
        Assert.Equal(before, await _factory.CatalogueStateAsync());
    }

    /// <summary>
    /// The criterion that the body cannot name a business: a submitted business id is not bound, and
    /// the change lands on the caller's own product.
    /// </summary>
    [Fact]
    public async Task A_submitted_business_id_is_ignored()
    {
        await _factory.ResetAsync();
        var businessB = await _factory.ProductIdAsync(E2ETestFixture.BusinessBProductName);

        var response = await _factory.BusinessB().PostAsync(Uri, Json($$"""
        {"businessId":{{_factory.BusinessAId}},"items":[
          {"productId":{{businessB}},"expectedLowStockThreshold":5,"expectedRestockTo":60,
           "lowStockThreshold":6,"restockTo":66}
        ]}
        """));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal((6, 66), await _factory.ReorderSettingsAsync(businessB));
        Assert.Equal(
            (10, 30),
            await _factory.ReorderSettingsAsync(await _factory.ProductIdAsync(E2ETestFixture.ReorderProductName)));
    }

    [Fact]
    public async Task An_empty_list_is_refused_and_writes_nothing()
    {
        await _factory.ResetAsync();
        var before = await _factory.CatalogueStateAsync();

        var response = await _factory.BusinessA().PostAsync(Uri, Json("""{"items":[]}"""));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains(
            BulkProductReorderSettingsPolicy.ItemsRequiredMessage,
            await MessageAsync(response),
            StringComparison.Ordinal);
        Assert.Equal(before, await _factory.CatalogueStateAsync());
    }

    [Fact]
    public async Task A_body_with_no_items_at_all_is_refused()
    {
        await _factory.ResetAsync();

        var response = await _factory.BusinessA().PostAsync(Uri, Json("{}"));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains(
            BulkProductReorderSettingsPolicy.ItemsRequiredMessage,
            await MessageAsync(response),
            StringComparison.Ordinal);
    }

    [Fact]
    public async Task More_than_the_cap_is_refused_before_anything_is_read()
    {
        await _factory.ResetAsync();
        var settingsBefore = await _factory.ReorderSettingsStateAsync();
        var items = string.Join(
            ",",
            Enumerable.Range(1, BulkProductReorderSettingsPolicy.MaximumItems + 1).Select(id =>
                string.Create(
                    CultureInfo.InvariantCulture,
                    $$"""{"productId":{{id}},"expectedLowStockThreshold":0,"expectedRestockTo":0,"lowStockThreshold":1,"restockTo":1}""")));

        var response = await _factory.BusinessA().PostAsync(Uri, Json($$"""{"items":[{{items}}]}"""));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains(
            BulkProductReorderSettingsPolicy.TooManyItemsMessage,
            await MessageAsync(response),
            StringComparison.Ordinal);
        Assert.Equal(settingsBefore, await _factory.ReorderSettingsStateAsync());
    }

    [Fact]
    public async Task The_cap_itself_is_accepted()
    {
        await _factory.ResetAsync();
        var reorder = await _factory.ProductIdAsync(E2ETestFixture.ReorderProductName);

        // One real product and the rest unknown ids: the request is refused for the unknown ones,
        // which is the point - the size itself is not what refuses it.
        var items = string.Join(
            ",",
            Enumerable.Range(0, BulkProductReorderSettingsPolicy.MaximumItems).Select(index =>
                string.Create(
                    CultureInfo.InvariantCulture,
                    $$"""{"productId":{{(index == 0 ? reorder : 900000 + index)}},"expectedLowStockThreshold":10,"expectedRestockTo":30,"lowStockThreshold":11,"restockTo":31}""")));

        var response = await _factory.BusinessA().PostAsync(Uri, Json($$"""{"items":[{{items}}]}"""));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.DoesNotContain(
            BulkProductReorderSettingsPolicy.TooManyItemsMessage,
            await MessageAsync(response),
            StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_duplicate_product_id_is_refused_and_writes_nothing()
    {
        await _factory.ResetAsync();
        var reorder = await _factory.ProductIdAsync(E2ETestFixture.ReorderProductName);
        var before = await _factory.CatalogueStateAsync();

        var response = await _factory.BusinessA().PostAsync(Uri, Json($$"""
        {"items":[
          {"productId":{{reorder}},"expectedLowStockThreshold":10,"expectedRestockTo":30,
           "lowStockThreshold":12,"restockTo":40},
          {"productId":{{reorder}},"expectedLowStockThreshold":10,"expectedRestockTo":30,
           "lowStockThreshold":13,"restockTo":41}
        ]}
        """));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(
            [(reorder, BulkProductReorderSettingsPolicy.DuplicateProductMessage)],
            await RefusedItemsAsync(response));
        Assert.Equal((10, 30), await _factory.ReorderSettingsAsync(reorder));
        Assert.Equal(before, await _factory.CatalogueStateAsync());
    }

    /// <summary>
    /// Every invalid item is named with the policy's own sentence, and one invalid item refuses the
    /// whole batch - the valid item beside it is not written either.
    /// </summary>
    [Fact]
    public async Task Every_item_that_fails_the_restock_policy_is_named_and_nothing_is_written()
    {
        await _factory.ResetAsync();
        var reorder = await _factory.ProductIdAsync(E2ETestFixture.ReorderProductName);
        var correction = await _factory.ProductIdAsync(E2ETestFixture.CorrectionProductName);
        var purchase = await _factory.ProductIdAsync(E2ETestFixture.PurchaseProductName);
        var before = await _factory.CatalogueStateAsync();

        var response = await _factory.BusinessA().PostAsync(Uri, Json($$"""
        {"items":[
          {"productId":{{reorder}},"expectedLowStockThreshold":10,"expectedRestockTo":30,
           "lowStockThreshold":-1,"restockTo":40},
          {"productId":{{correction}},"expectedLowStockThreshold":5,"expectedRestockTo":24,
           "lowStockThreshold":10,"restockTo":4},
          {"productId":{{purchase}},"expectedLowStockThreshold":0,"expectedRestockTo":0,
           "lowStockThreshold":1,"restockTo":2}
        ]}
        """));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(
            [
                (reorder, ProductRestockPolicy.NegativeLowStockThresholdMessage),
                (correction, ProductRestockPolicy.RestockToBelowThresholdMessage),
            ],
            await RefusedItemsAsync(response));

        // The whole batch, the valid third item included.
        Assert.Equal((0, 0), await _factory.ReorderSettingsAsync(purchase));
        Assert.Equal(before, await _factory.CatalogueStateAsync());
        Assert.Equal((10, 30), await _factory.ReorderSettingsAsync(reorder));
        Assert.Equal((5, 24), await _factory.ReorderSettingsAsync(correction));
    }

    [Fact]
    public async Task An_item_carrying_no_values_at_all_is_refused()
    {
        await _factory.ResetAsync();
        var reorder = await _factory.ProductIdAsync(E2ETestFixture.ReorderProductName);

        var response = await _factory.BusinessA().PostAsync(
            Uri, Json($$"""{"items":[{"productId":{{reorder}}}]}"""));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(
            [
                (reorder, BulkProductReorderSettingsPolicy.ExpectedValuesRequiredMessage),
                (reorder, BulkProductReorderSettingsPolicy.ValuesRequiredMessage),
            ],
            await RefusedItemsAsync(response));
        Assert.Equal((10, 30), await _factory.ReorderSettingsAsync(reorder));
    }

    /// <summary>
    /// An item that is not there at all. JSON can carry <c>null</c> as an array element whatever the
    /// element type declares, so it is refused as a refusal about the request - there is no product
    /// for it to name - rather than reaching anything that would read a product id out of it.
    /// </summary>
    [Fact]
    public async Task A_missing_item_is_refused()
    {
        await _factory.ResetAsync();

        var response = await _factory.BusinessA().PostAsync(Uri, Json("""{"items":[null]}"""));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains(
            BulkProductReorderSettingsPolicy.MissingItemMessage,
            await MessageAsync(response),
            StringComparison.Ordinal);
        Assert.Empty(await RefusedItemsAsync(response));
    }

    /// <summary>
    /// The three ids that are refused identically, and the criterion that the refusal reveals
    /// nothing: an id that does not exist anywhere, one that is the other business's, and one of the
    /// caller's own that is retired are answered with the same status and the same sentence, so a
    /// caller cannot learn from it whether the id exists elsewhere.
    /// </summary>
    [Fact]
    public async Task An_unknown_a_cross_business_and_a_retired_id_are_refused_identically()
    {
        await _factory.ResetAsync();
        var businessB = await _factory.ProductIdAsync(E2ETestFixture.BusinessBProductName);
        await _factory.DeactivateAsync(E2ETestFixture.CorrectionProductName);
        var retired = await _factory.ProductIdAsync(E2ETestFixture.CorrectionProductName);
        var before = await _factory.CatalogueStateAsync();

        var unknown = await RefusalAsync(999999);
        var crossBusiness = await RefusalAsync(businessB);
        var retiredRefusal = await RefusalAsync(retired);

        Assert.Equal(unknown, crossBusiness);
        Assert.Equal(unknown, retiredRefusal);
        Assert.Contains(
            BulkProductReorderSettingsPolicy.UnavailableProductMessage, unknown, StringComparison.Ordinal);

        // Neither business's products moved, the other business's product included.
        Assert.Equal((5, 60), await _factory.ReorderSettingsAsync(businessB));
        Assert.Equal(before, await _factory.CatalogueStateAsync());
    }

    /// <summary>
    /// One refused id refuses the whole batch: the caller's own valid product in the same request is
    /// not written.
    /// </summary>
    [Fact]
    public async Task One_unavailable_id_refuses_the_whole_batch()
    {
        await _factory.ResetAsync();
        var reorder = await _factory.ProductIdAsync(E2ETestFixture.ReorderProductName);

        var response = await _factory.BusinessA().PostAsync(Uri, Json($$"""
        {"items":[
          {"productId":{{reorder}},"expectedLowStockThreshold":10,"expectedRestockTo":30,
           "lowStockThreshold":12,"restockTo":40},
          {"productId":999999,"expectedLowStockThreshold":0,"expectedRestockTo":0,
           "lowStockThreshold":1,"restockTo":1}
        ]}
        """));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal((10, 30), await _factory.ReorderSettingsAsync(reorder));
    }

    /// <summary>
    /// The regression this endpoint's concurrency rule exists for: the values the client read change
    /// between that read and this write, so the batch is refused with <c>409</c>, the conflicting
    /// product is named with its <em>current</em> two values, and nothing at all is written - the
    /// valid item beside it included.
    /// </summary>
    [Fact]
    public async Task A_change_between_the_clients_read_and_the_write_is_a_409_that_writes_nothing()
    {
        await _factory.ResetAsync();
        var reorder = await _factory.ProductIdAsync(E2ETestFixture.ReorderProductName);
        var correction = await _factory.ProductIdAsync(E2ETestFixture.CorrectionProductName);

        // What the client read, and then somebody else's change committing in between.
        await _factory.SetReorderSettingsAsync(reorder, lowStockThreshold: 7, restockTo: 21);
        var before = await _factory.CatalogueStateAsync();
        var settingsBefore = await _factory.ReorderSettingsStateAsync();

        var response = await _factory.BusinessA().PostAsync(Uri, Json($$"""
        {"items":[
          {"productId":{{reorder}},"expectedLowStockThreshold":10,"expectedRestockTo":30,
           "lowStockThreshold":12,"restockTo":40},
          {"productId":{{correction}},"expectedLowStockThreshold":5,"expectedRestockTo":24,
           "lowStockThreshold":6,"restockTo":26}
        ]}
        """));

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        using var problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var conflicts = problem.RootElement.GetProperty("conflicts");
        Assert.Equal(1, conflicts.GetArrayLength());
        Assert.Equal(reorder, conflicts[0].GetProperty("productId").GetInt64());
        Assert.Equal(7, conflicts[0].GetProperty("lowStockThreshold").GetInt32());
        Assert.Equal(21, conflicts[0].GetProperty("restockTo").GetInt32());
        Assert.Equal(
            BulkProductReorderSettingsPolicy.ConflictMessage,
            problem.RootElement.GetProperty("message").GetString());

        // Nothing was written: not the conflicting product, and not the one that agreed.
        Assert.Equal((7, 21), await _factory.ReorderSettingsAsync(reorder));
        Assert.Equal((5, 24), await _factory.ReorderSettingsAsync(correction));
        Assert.Equal(settingsBefore, await _factory.ReorderSettingsStateAsync());
        Assert.Equal(before, await _factory.CatalogueStateAsync());
    }

    /// <summary>
    /// The batch is not a product edit: the settings it writes are the only thing it writes, and the
    /// product edit, the GST rule and the price-tracking state are all still what they were. The
    /// published product payload is also unchanged in shape, which is the issue's criterion that the
    /// existing contracts stay as they are.
    /// </summary>
    [Fact]
    public async Task Nothing_but_the_two_settings_and_updated_at_is_written()
    {
        await _factory.ResetAsync();
        var reorder = await _factory.ProductIdAsync(E2ETestFixture.ReorderProductName);
        var payloadBefore = await ProductPayloadAsync(reorder);

        var response = await _factory.BusinessA().PostAsync(Uri, Json($$"""
        {"items":[{"productId":{{reorder}},"expectedLowStockThreshold":10,"expectedRestockTo":30,
          "lowStockThreshold":3,"restockTo":9}]}
        """));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var payloadAfter = await ProductPayloadAsync(reorder);
        Assert.Equal(payloadBefore.Keys.Order(StringComparer.Ordinal), payloadAfter.Keys.Order(StringComparer.Ordinal));
        foreach (var (key, value) in payloadBefore)
        {
            // The two settings, the instant, and the three values the published payload derives
            // from the settings themselves (ProductReorderPolicy's, unchanged by this endpoint).
            if (key is "lowStockThreshold" or "restockTo" or "updatedAt"
                or "needToOrder" or "isLowStock" or "isReorderAlert")
            {
                continue;
            }

            Assert.Equal(value, payloadAfter[key]);
        }

        Assert.Equal("3", payloadAfter["lowStockThreshold"]);
        Assert.Equal("9", payloadAfter["restockTo"]);
    }

    /// <summary>
    /// The single-product edit is untouched by all of this: it still writes the whole product,
    /// reorder settings included.
    /// </summary>
    [Fact]
    public async Task The_single_product_edit_still_writes_the_reorder_settings()
    {
        await _factory.ResetAsync();
        var reorder = await _factory.ProductIdAsync(E2ETestFixture.ReorderProductName);

        var response = await _factory.BusinessA().PutAsync($"/api/products/{reorder}", Json($$"""
        {"name":"{{E2ETestFixture.ReorderProductName}}","unit":"unit","lowStockThreshold":4,
         "restockTo":44,"isActive":true}
        """));

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal((4, 44), await _factory.ReorderSettingsAsync(reorder));
    }

    /// <summary>
    /// The refusal for one id on its own, as everything about it a caller can read except the id it
    /// submitted itself: the status and every sentence in the body. Two ids that produce the same
    /// value here are indistinguishable to the caller, which is the criterion.
    /// </summary>
    private async Task<string> RefusalAsync(long productId)
    {
        var response = await _factory.BusinessA().PostAsync(Uri, Json(string.Create(
            CultureInfo.InvariantCulture,
            $$"""{"items":[{"productId":{{productId}},"expectedLowStockThreshold":1,"expectedRestockTo":2,"lowStockThreshold":3,"restockTo":4}]}""")));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var refused = Assert.Single(await RefusedItemsAsync(response));
        Assert.Equal(productId, refused.ProductId);

        return $"{(int)response.StatusCode}|{await MessageAsync(response)}|{refused.Message}";
    }

    /// <summary>Each refused item of a <c>400</c>, in the order the response lists them.</summary>
    private static async Task<IReadOnlyList<(long ProductId, string Message)>> RefusedItemsAsync(
        HttpResponseMessage response)
    {
        using var problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync());

        return problem.RootElement.TryGetProperty("refusedItems", out var items)
            ? [.. items.EnumerateArray().Select(item => (
                item.GetProperty("productId").GetInt64(),
                item.GetProperty("message").GetString()!))]
            : [];
    }

    private static async Task<string> MessageAsync(HttpResponseMessage response)
    {
        using var problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync());

        return problem.RootElement.TryGetProperty("message", out var message)
            ? message.GetString() ?? string.Empty
            : await response.Content.ReadAsStringAsync();
    }

    /// <summary>The published product payload as a flat map, so its shape can be compared literally.</summary>
    private async Task<IReadOnlyDictionary<string, string>> ProductPayloadAsync(long productId)
    {
        var response = await _factory.BusinessA().GetAsync($"/api/products/{productId}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());

        return document.RootElement.EnumerateObject()
            .ToDictionary(property => property.Name, property => property.Value.ToString(), StringComparer.Ordinal);
    }

    private static StringContent Json(string body) => new(body, Encoding.UTF8, "application/json");

    /// <summary>
    /// The API hosted the way the end-to-end harness hosts it - the dedicated E2E environment, its
    /// two synthetic businesses with their own products, and a disposable relational database.
    /// </summary>
    public sealed class ApiFactory : WebApplicationFactory<Program>
    {
        private readonly SqliteConnection _connection = new("Data Source=:memory:");

        public ApiFactory()
        {
            // Hosting must not depend on the process's current directory; see E2ETestHostContentRoot.
            E2ETestHostContentRoot.Pin();
            _connection.Open();
        }

        public HttpClient BusinessA() => As(E2ETestActors.BusinessAOwner.Key);

        public HttpClient BusinessB() => As(E2ETestActors.BusinessBOwner.Key);

        public int BusinessAId => BusinessIdOf(E2ETestFixture.PurchaseProductName);

        /// <summary>
        /// Puts every product of both businesses back to the reorder settings and the active state
        /// the fixture ships with, so each test starts from the same catalogue whatever order the
        /// tests ran in. Those three columns are the only ones these tests change.
        /// </summary>
        public async Task ResetAsync()
        {
            await using var db = Database();

            foreach (var product in await db.Products.ToListAsync())
            {
                (product.LowStockThreshold, product.RestockTo) = product.Name switch
                {
                    E2ETestFixture.ReorderProductName => (10, 30),
                    E2ETestFixture.CorrectionProductName => (5, 24),
                    E2ETestFixture.BusinessBProductName => (5, 60),
                    _ => (0, 0),
                };
                product.IsActive = true;
                product.UpdatedAt = SeededUpdatedAt;
            }

            await db.SaveChangesAsync();
        }

        /// <summary>Takes one product out of the working catalogue, without touching anything else.</summary>
        public async Task DeactivateAsync(string productName)
        {
            await using var db = Database();

            var product = await db.Products.SingleAsync(candidate => candidate.Name == productName);
            product.IsActive = false;
            await db.SaveChangesAsync();
        }

        /// <summary>Writes one product's settings from outside the endpoint, as another caller would.</summary>
        public async Task SetReorderSettingsAsync(long productId, int lowStockThreshold, int restockTo)
        {
            await using var db = Database();

            var product = await db.Products.SingleAsync(candidate => candidate.Id == productId);
            product.LowStockThreshold = lowStockThreshold;
            product.RestockTo = restockTo;
            await db.SaveChangesAsync();
        }

        public async Task<long> ProductIdAsync(string productName)
        {
            await using var db = Database();
            return (await db.Products.AsNoTracking()
                .SingleAsync(product => product.Name == productName)).Id;
        }

        public async Task<(int LowStockThreshold, int RestockTo)> ReorderSettingsAsync(long productId)
        {
            await using var db = Database();

            var product = await db.Products.AsNoTracking()
                .SingleAsync(candidate => candidate.Id == productId);
            return (product.LowStockThreshold, product.RestockTo);
        }

        public async Task<DateTime> UpdatedAtAsync(long productId)
        {
            await using var db = Database();

            return (await db.Products.AsNoTracking()
                .SingleAsync(candidate => candidate.Id == productId)).UpdatedAt;
        }

        /// <summary>
        /// Every product's two reorder settings of both businesses, as one comparable value: what a
        /// refused batch must leave exactly as it was.
        /// </summary>
        public async Task<string> ReorderSettingsStateAsync()
        {
            await using var db = Database();

            var products = await db.Products.AsNoTracking().OrderBy(product => product.Id)
                .Select(product =>
                    $"{product.Id}:{product.LowStockThreshold}:{product.RestockTo}:{product.UpdatedAt:O}")
                .ToListAsync();

            return string.Join("|", products);
        }

        /// <summary>
        /// Every product of both businesses with everything about it <em>except</em> the two reorder
        /// settings and <c>UpdatedAt</c>, as one comparable value - so a batch can be shown to have
        /// moved those three and nothing else: no name, SKU, unit label, category, active state, GST
        /// rule, stock quantity, cost or valuation, and no price-tracking mapping.
        /// </summary>
        public async Task<string> CatalogueStateAsync()
        {
            await using var db = Database();

            var products = await db.Products.AsNoTracking().OrderBy(product => product.Id)
                .Select(product =>
                    $"{product.Id}:{product.BusinessId}:{product.Name}:{product.Sku}:{product.Unit}:" +
                    $"{product.Description}:{product.IsActive}:{product.CategoryId}:{product.GstRule}:" +
                    $"{product.QuantityInStock}:{product.OnOrderQuantity}:{product.AverageUnitCost}:" +
                    $"{product.CostingQuantity}:{product.InventoryValue}:{product.CreatedAt:O}")
                .ToListAsync();
            var tracking = await db.ProductPriceTrackings.AsNoTracking().OrderBy(entry => entry.Id)
                .Select(entry => $"{entry.Id}:{entry.ProductId}:{entry.Status}:{entry.SearchName}")
                .ToListAsync();
            var adjustments = await db.StockAdjustments.AsNoTracking().OrderBy(entry => entry.Id)
                .Select(entry =>
                    $"{entry.Id}:{entry.ProductId}:{entry.QuantityChange}:{entry.QuantityAfter}:" +
                    $"{entry.UnitCost}:{entry.TotalCost}")
                .ToListAsync();

            return string.Join("|", products.Concat(tracking).Concat(adjustments));
        }

        private static readonly DateTime SeededUpdatedAt =
            new(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc);

        private int BusinessIdOf(string productName)
        {
            using var db = Database();
            return db.Products.AsNoTracking().Single(product => product.Name == productName).BusinessId;
        }

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment(E2ETestEnvironment.EnvironmentName);

            // The E2E environment is not one of the environments that migrate automatically, so
            // this disposable database opts in with the setting that exists for exactly that case.
            builder.UseSetting("Database:AllowAutomaticMigrationUnsafeOutsideDevelopment", "true");

            builder.ConfigureServices(services =>
            {
                var dbContextOptions = services.SingleOrDefault(
                    d => d.ServiceType == typeof(DbContextOptions<AppDbContext>));
                if (dbContextOptions is not null)
                {
                    services.Remove(dbContextOptions);
                }

                services.AddDbContext<AppDbContext>(options => options.UseSqlite(_connection));
            });
        }

        protected override void Dispose(bool disposing)
        {
            base.Dispose(disposing);
            if (disposing)
            {
                _connection.Dispose();
            }
        }

        private HttpClient As(string actorKey)
        {
            var client = CreateClient();
            client.DefaultRequestHeaders.TryAddWithoutValidation(E2ETestActors.ActorHeaderName, actorKey);
            return client;
        }

        /// <summary>
        /// An unrestricted context for arranging and verifying both businesses' rows from outside
        /// the boundary, never over HTTP. Resolving <c>Services</c> starts the host, which is what
        /// creates the schema and seeds the fixture this then reads.
        /// </summary>
        private AppDbContext Database()
        {
            _ = Services;
            return TestAppDbContext.Unrestricted(
                new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_connection).Options);
        }
    }
}
