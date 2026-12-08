using System.Diagnostics;

using Inventory.Application.Access;
using Inventory.Application.Gst;
using Inventory.Application.PriceCatalogue;
using Inventory.Application.Products;
using Inventory.Application.Purchases;
using Inventory.Application.Reporting.Dashboard;
using Inventory.Domain.PriceCatalogue;
using Inventory.Domain.Products;
using InventoryApi.Adapters.Mapping;
using InventoryApi.Auth;
using InventoryApi.DTOs;
using InventoryApi.Http;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Identity.Web.Resource;

namespace InventoryApi.Controllers;

/// <summary>
/// The product catalogue, its stock-planning projections and each product's GST rule. Day-to-day
/// inventory work, so every action requires <c>Inventory.Operate</c> (issue #525) - the catalogue is
/// what an Operator refills machines from, and the product GST rule is configuration an Operator
/// maintains alongside it rather than a separate capability in the agreed table.
///
/// <para><b>Since issue #736 the catalogue is also maintained here</b> (parent #329 decision P2):
/// <c>POST</c> creates a product, <c>PUT</c> accepts its name, selling price and category as well as
/// the local fields it always accepted, and <c>DELETE</c> refuses a product anything refers to. They
/// require the same <c>Inventory.Operate</c> as every other action on this controller - maintaining
/// the catalogue is the same day-to-day inventory work as refilling from it - so no new capability
/// is introduced, and a read-only support session is refused by the central rule that allows it only
/// <c>GET</c> and <c>HEAD</c> (issue #551).</para>
///
/// <para><b>The catalogue read actions withhold <c>inventoryValue</c> from a caller without
/// <c>Dashboard.ViewFinancials</c></b> (issue #698). Summing that field over the catalogue gives the
/// valuation issue #527 withholds from the Dashboard and <see cref="InventoryValueSummary"/> refuses
/// outright, so leaving it on these responses left the figure readable by anyone who could list
/// products. The endpoints stay open to every role that may operate inventory - unit cost, selling
/// price and every stock figure are unchanged - and only the response shape differs, decided once
/// per request from <see cref="CurrentCapabilities"/> and never from a role name.</para>
///
/// <para><b>Issue #938 added the "Track supplier prices" switch on the same capability</b> (fourth
/// task of #817): <c>GET price-tracking</c>, <c>GET {id}/price-tracking</c> and
/// <c>PUT {id}/price-tracking</c>. Deciding which of its products a business wants priced at
/// suppliers is the same day-to-day catalogue work as the rest of this controller, which is the
/// "existing product-edit capability" that issue names, so no new capability is declared - and the
/// write is refused in a read-only support session and in a role preview by those features' own
/// method rules rather than by anything written here. The matched status publishes the shared master
/// product's name and size, which is a member-facing read of a platform table bounded by that issue's
/// own review; see docs/architecture.md § Tenant ownership.</para>
///
/// <para><b>Issue #1049 added the business lookup of the shared master products on the same
/// capability</b>: <c>GET master-product-suggestions</c>. Looking a product up in order to create it
/// is the same catalogue work as creating it, so it declares nothing of its own and is the same
/// authorization class as <see cref="Create"/> - no platform-admin policy and no new class. It is the
/// second member-facing read of a platform table on this controller and the wider one: the owner
/// decided on 1 November 2026 that a business may see a master product's id, brand, name and size
/// through this lookup, which is why it is a separately reviewed read rather than a widening of
/// #938's name-and-size limit, and that limit is unchanged. See docs/architecture.md § Tenant
/// ownership.</para>
///
/// <para><b>Issue #1051 let <see cref="Create"/> link the product it creates to one of those master
/// products</b>, on the same capability and with no new field on any other action: a create may carry
/// the selection the lookup answered with, and the server writes one <c>Matched</c> price-tracking
/// mapping for it when - and only when - the submitted Name and unit label are still the ones it
/// recomputes from that master product. It is the only place in the application where a business
/// decides which master product one of its products is, it is bounded to a product being created, and
/// a Super Admin may still undo it. See docs/architecture.md § Tracking supplier prices on a
/// product.</para>
///
/// <para><b>Issue #1076 added "Set GST rule in bulk" on the same capability</b>:
/// <c>POST gst-rule/bulk-preview</c> and <c>POST gst-rule/bulk</c>. Configuring the GST rule of
/// every product that has none is the same configuration as configuring one product's rule, which
/// is the "same permission as the existing single-product GST rule operation" that issue requires,
/// so no new capability is declared and no endpoint-specific bypass exists - a read-only support
/// session and a role preview are refused by those features' own central method rules, because both
/// actions are <c>POST</c>. Both are configuration only: they reach no purchase, classification,
/// cost, quantity, valuation, sale or supplier rule. See docs/architecture.md § Product and
/// supplier GST rules.</para>
///
/// <para><b>Issue #1406 added the batch reorder-settings change on the same capability</b>:
/// <c>POST reorder-settings/bulk</c>. Changing a product's Low Stock Threshold and Restock To is what
/// <see cref="Update"/> already does on this controller's existing <c>Inventory.Operate</c>, so doing
/// it for a list of products declares no capability of its own and no endpoint-specific bypass
/// exists - a read-only support session and a role preview are refused by those features' own central
/// method rules, because it is a <c>POST</c>. It writes those two settings and <c>UpdatedAt</c> and
/// nothing else, for the whole list or for none of it. See docs/architecture.md § Manual catalogue:
/// who owns a product's fields.</para>
/// </summary>
[ApiController]
[Route("api/[controller]")]
[Authorize]
[RequiredScope("access_as_user")]
[RequireCapability(Capability.InventoryOperate)]
public class ProductsController : ControllerBase
{
    private readonly ListProducts _listProducts;
    private readonly GetProduct _getProduct;
    private readonly ListLowStockProducts _listLowStockProducts;

    /// <summary>
    /// Injected per issue #303's acceptance criteria, which list every product use case the retired
    /// <c>ProductService</c> delegator wrapped. It was unreachable until issue #736 gave it
    /// <see cref="Create"/>: products used to arrive only through the Nayax catalogue import, which
    /// left a business with no sales provider unable to stock anything at all (parent #329).
    /// </summary>
    private readonly CreateProduct _createProduct;
    private readonly UpdateProduct _updateProduct;
    private readonly DeleteProduct _deleteProduct;
    private readonly GetInventoryValuationSummary _getInventoryValuationSummary;
    private readonly GetProductPriceComparison _getProductPriceComparison;
    private readonly GetProductGstRule _getProductGstRule;
    private readonly SetProductGstRule _setProductGstRule;

    /// <summary>
    /// "Set GST rule in bulk" (issue #1076): the preview that counts the products carrying no rule,
    /// and the apply that configures exactly those as one transaction. The single-product use cases
    /// above are untouched by it.
    /// </summary>
    private readonly PreviewBulkProductGstRule _previewBulkProductGstRule;
    private readonly SetBulkProductGstRule _setBulkProductGstRule;

    /// <summary>
    /// The batch reorder-settings change (issue #1406): the Low Stock Threshold and Restock To of a
    /// list of this business's products, all or nothing. <see cref="UpdateProduct"/> above is
    /// untouched by it and remains the only way to change anything else about a product.
    /// </summary>
    private readonly SetBulkProductReorderSettings _setBulkProductReorderSettings;
    private readonly GetProductPriceTracking _getProductPriceTracking;
    private readonly SetProductPriceTracking _setProductPriceTracking;
    private readonly ListTrackedProducts _listTrackedProducts;

    /// <summary>
    /// The business lookup of the shared master products (issue #1049): the read behind
    /// <see cref="MasterProductSuggestions"/>, which the product form's Name autocomplete (#1052)
    /// will call and the create that links a product to one (#1051) will build on.
    /// </summary>
    private readonly SuggestMasterProducts _suggestMasterProducts;
    private readonly CurrentCapabilities _capabilities;

    public ProductsController(
        ListProducts listProducts,
        GetProduct getProduct,
        ListLowStockProducts listLowStockProducts,
        CreateProduct createProduct,
        UpdateProduct updateProduct,
        DeleteProduct deleteProduct,
        GetInventoryValuationSummary getInventoryValuationSummary,
        GetProductPriceComparison getProductPriceComparison,
        GetProductGstRule getProductGstRule,
        SetProductGstRule setProductGstRule,
        PreviewBulkProductGstRule previewBulkProductGstRule,
        SetBulkProductGstRule setBulkProductGstRule,
        SetBulkProductReorderSettings setBulkProductReorderSettings,
        GetProductPriceTracking getProductPriceTracking,
        SetProductPriceTracking setProductPriceTracking,
        ListTrackedProducts listTrackedProducts,
        SuggestMasterProducts suggestMasterProducts,
        CurrentCapabilities capabilities)
    {
        _capabilities = capabilities;
        _suggestMasterProducts = suggestMasterProducts;
        _getProductGstRule = getProductGstRule;
        _setProductGstRule = setProductGstRule;
        _previewBulkProductGstRule = previewBulkProductGstRule;
        _setBulkProductGstRule = setBulkProductGstRule;
        _setBulkProductReorderSettings = setBulkProductReorderSettings;
        _getProductPriceTracking = getProductPriceTracking;
        _setProductPriceTracking = setProductPriceTracking;
        _listTrackedProducts = listTrackedProducts;
        _listProducts = listProducts;
        _getProduct = getProduct;
        _listLowStockProducts = listLowStockProducts;
        _createProduct = createProduct;
        _updateProduct = updateProduct;
        _deleteProduct = deleteProduct;
        _getInventoryValuationSummary = getInventoryValuationSummary;
        _getProductPriceComparison = getProductPriceComparison;
    }

    /// <summary>
    /// The catalogue listing.
    ///
    /// <para><strong>A retired product is not in it</strong> (issue #736): a product with history is
    /// retired through <c>isActive</c> rather than deleted, and a retired product is one the business
    /// has taken out of use - it must not be offered to purchase from, count, pick or refill. The
    /// listing therefore answers the working catalogue, and <c>includeRetired=true</c> is the
    /// explicit way to ask for every product the business owns, which is how a retired one is found
    /// again to reactivate and how a tool that reaches into history lists its products. A single
    /// product is answered by <see cref="Get"/> whether it is retired or not.</para>
    ///
    /// <para>This is a deliberate read-contract change, required by the issue's criterion that a
    /// deactivated product is hidden from lists, pick lists and reorder while keeping all of its
    /// history and staying reactivatable. The Angular screens are issue #737 (B2) and still call
    /// this endpoint without the parameter, so until they pass it the ones that need a retired
    /// product - the catalogue page's reactivation path, the Admin costing-repair and
    /// AVCO-transition tools and the stock-history product filter - see only active products; see
    /// docs/architecture.md § Manual catalogue: who owns a product's fields.</para>
    ///
    /// <para><strong>No stock history.</strong> Each product's <c>stockAdjustments</c> key is
    /// omitted here: no reader of the listing uses the movements, and every product's whole history
    /// made each search a download large enough for a search typed after a pause to overtake the
    /// previous one on a slow connection. <see cref="Get"/> and the stock endpoints still answer
    /// them.</para>
    /// </summary>
    [HttpGet]
    public async Task<ActionResult<IEnumerable<ProductResponse>>> GetAll(
        [FromQuery] string? search,
        [FromQuery] long? categoryId,
        [FromQuery] bool? lowStockOnly,
        [FromQuery] bool? includeRetired,
        CancellationToken ct)
    {
        var visibility = await _capabilities.ForCurrentRequestAsync(ct);
        var listing = await _listProducts.Handle(
            new ProductCatalogFilter(search, categoryId, includeRetired == true),
            lowStockOnly,
            ct);
        ReorderListingMetadataHeaders.Publish(Response, listing);
        // The listing leaves each product's stock history out: nothing that reads it uses the
        // movements, and a single product and the stock endpoints still serve them.
        return Ok(listing.Products
            .Select(product => ProductRecordResponseMapper.ToResponse(product, visibility, includeStockHistory: false))
            .ToList());
    }

    /// <summary>
    /// One product, retired or not (issue #736). It is the read that keeps a retired product's facts
    /// and its history reachable while <see cref="GetAll"/> leaves it out of the working catalogue,
    /// and <c>PUT</c> on the same id with <c>isActive: true</c> is how it is reactivated.
    /// </summary>
    [HttpGet("{id:long}")]
    public async Task<ActionResult<ProductResponse>> Get(long id, CancellationToken ct = default)
    {
        var visibility = await _capabilities.ForCurrentRequestAsync(ct);
        var product = await _getProduct.Handle(id, ct);
        return product is null ? NotFound() : Ok(ProductRecordResponseMapper.ToResponse(product, visibility));
    }

    /// <summary>
    /// The business's inventory valuation: quantity at cost, and the total value of it.
    ///
    /// <para><strong>It needs <c>Dashboard.ViewFinancials</c> as well as the controller's
    /// <c>Inventory.Operate</c></strong> (issue #681). Issue #527 established that the exact value
    /// of a business's inventory at cost is a financial figure an Operator is not shown: the
    /// dashboard omits <c>inventory.inventoryValueAtCost</c> from the response entirely for a role
    /// without that capability. This endpoint reports the same figure, broken down, so leaving it on
    /// the catalogue's own capability made the dashboard's redaction a presentation detail rather
    /// than a boundary - an Operator could read the number directly. Capability requirements
    /// accumulate down an endpoint, so this narrows one action and widens nothing: a Manager and an
    /// Owner hold both capabilities and are unaffected.</para>
    /// </summary>
    /// <response code="200">The valuation summary.</response>
    /// <response code="403">
    /// The caller's role does not grant <c>Dashboard.ViewFinancials</c> - today an Operator. The
    /// refusal names no capability and no role, like every other capability refusal.
    /// </response>
    [HttpGet("inventory-value-summary")]
    [RequireCapability(Capability.DashboardViewFinancials)]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public Task<InventoryValuationSummaryDto> InventoryValueSummary(CancellationToken ct) =>
        _getInventoryValuationSummary.Handle(ct);

    [HttpGet("{id:long}/price-history")]
    public async Task<ActionResult<ProductPriceComparisonDto>> PriceHistory(long id, CancellationToken ct)
    {
        if (await _getProduct.Handle(id, ct) is null)
        {
            return NotFound();
        }

        return Ok(await _getProductPriceComparison.Handle(id, ct));
    }

    /// <summary>
    /// The reorder alerts for the filtered catalogue.
    ///
    /// <para>The body is the same JSON array it has always been. Since issue #726 reorder has two
    /// modes, so the response also carries <c>X-Reorder-Mode</c> and - in storage-only mode -
    /// <c>X-Reorder-Machine-Need-Unavailable-Reason</c>, because a row with
    /// <c>machineReplenishmentNeed: 0</c> means something different in each mode and an empty list
    /// still has a mode. See <see cref="ReorderListingMetadataHeaders"/>. The same metadata is
    /// published by <see cref="GetAll"/> when <c>lowStockOnly=true</c>, which is this same use
    /// case.</para>
    /// </summary>
    [HttpGet("alerts/low-stock")]
    public async Task<ActionResult<IEnumerable<ProductResponse>>> LowStock(
        [FromQuery] string? search,
        [FromQuery] long? categoryId,
        CancellationToken ct)
    {
        var visibility = await _capabilities.ForCurrentRequestAsync(ct);
        var listing = await _listLowStockProducts.Handle(
            // A retired product never alerts: ProductReorderPolicy.IsReorderAlert requires an
            // active product, and that stays the authority. Excluding them from the read as well
            // only narrows the SQL - it cannot change which rows alert.
            new ProductCatalogFilter(search, categoryId, IncludeRetired: false), ct);
        ReorderListingMetadataHeaders.Publish(Response, listing);
        return Ok(listing.Products
            .Select(item => ProductRecordResponseMapper.ToResponse(item, visibility))
            .ToList());
    }

    /// <summary>
    /// The one deliberate, human-approved error-path change in issue #303 (approved by the repository
    /// owner in the review of PR #355). Every outcome a client can cause is unchanged: 204 on success,
    /// 404 for an unknown id - still answered before validation - and 400 with the same
    /// <see cref="UpdateProductResult.ValidationError"/> text for invalid restock settings.
    ///
    /// What changed is the failure path the retired delegator could not distinguish: it signalled
    /// invalid settings by throwing <see cref="InvalidOperationException"/>, so this action had to
    /// wrap the call in a broad <c>catch (InvalidOperationException)</c> that also converted an
    /// unexpected failure from below the use case - an exhausted connection pool, a programming
    /// error - into a 400 echoing that exception's internal message. The use case now reports
    /// validation as an <see cref="UpdateProductOutcome"/>, so the catch is gone and such a failure
    /// propagates to <see cref="InventoryApi.Http.GlobalExceptionHandler"/>, which logs it once and
    /// answers a generic 500 that carries no exception message - the same shape issue #59 gave
    /// <c>StockController</c>. Pinned by
    /// <c>InventoryApi.Tests.Controllers.ProductsControllerTests</c>'s update error-path tests.
    ///
    /// <para>Since issue #895 one more refusal reaches that same <c>400</c>: a request that would
    /// blank a unit label the product already has. A product whose stored label is blank still
    /// accepts a blank one, so the Products list's Deactivate and Reactivate - which send the whole
    /// product back through this action - keep working for a legacy row.</para>
    /// </summary>
    [HttpPut("{id:long}")]
    public async Task<IActionResult> Update(long id, ProductUpdateDto dto, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(dto);

        var fields = new ProductUpdateFields(
            dto.Name,
            dto.Sku,
            dto.Description,
            dto.LowStockThreshold,
            dto.RestockTo,
            dto.Unit,
            dto.CategoryId,
            dto.IsActive);

        var result = await _updateProduct.Handle(id, fields, ct);
        return result.Outcome switch
        {
            UpdateProductOutcome.Success => NoContent(),
            UpdateProductOutcome.NotFound => NotFound(),
            _ => BadRequest(result.ValidationError),
        };
    }

    /// <summary>
    /// Creates a product this business maintains itself (issue #736, parent #329 decision P2). The
    /// business comes from the caller's membership and the response is the created product, read back
    /// through the ordinary catalogue read so a client gets the same shape
    /// <see cref="Get"/> answers - including which fields a provider manages, which for a product
    /// created here is none.
    ///
    /// <para><strong>Since issue #1051 it may also link the new product to the master product
    /// suggestion the operator created it from</strong> (parent #817): <c>selectedMasterProductId</c>
    /// with <c>trackSupplierPrices</c>, which defaults to <see langword="true"/> beside a selection
    /// because the link <em>is</em> the price-tracking row. Whether the link is made is the server's
    /// answer and not the client's - the Name and unit label are recomputed from the stored master
    /// product inside the create's own transaction and must still be the submitted ones - and a
    /// selection that no longer stands refuses the whole create with <c>409</c> and a stable code,
    /// storing nothing at all. Deciding which master product an <em>existing</em> product is remains
    /// the matcher's (#941) and the Super Admin review's (#928).</para>
    /// </summary>
    /// <response code="201">The created product, with its database-assigned id.</response>
    /// <response code="400">
    /// A validation refusal with its message: no name, no unit label (issue #895), opening stock
    /// above zero with no initial unit cost (issue #1238), negative restock settings, or a category
    /// this business does not own.
    /// </response>
    /// <response code="409">
    /// The selected master product does not stand (issue #1051): <c>master_product_unavailable</c>,
    /// <c>master_product_changed</c> or <c>master_product_refused</c> in the problem's <c>code</c>,
    /// with the sentence to show beside it. Nothing was created.
    /// </response>
    [HttpPost]
    [ProducesResponseType(StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<ProductResponse>> Create(ProductCreateDto dto, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(dto);

        var result = await _createProduct.Handle(
            new ProductCreateFields(
                dto.Name,
                dto.Sku,
                dto.Description,
                dto.QuantityInStock,
                dto.LowStockThreshold,
                dto.RestockTo,
                dto.Unit,
                dto.CategoryId,
                dto.IsActive,
                dto.InitialUnitCost,
                dto.SelectedMasterProductId,
                // Absent means "yes" beside a selection, which is the form's own default: an operator
                // who picked a product from the catalogue asked for its prices. The opt-out is an
                // explicit false, and what it then does is the Domain's rule rather than this
                // boundary's.
                dto.TrackSupplierPrices ?? true),
            ct);

        if (result.ConflictCode is { } conflictCode)
        {
            return MasterProductSelectionConflict(conflictCode, result.ValidationError!);
        }

        if (!result.IsValid) return BadRequest(result.ValidationError);

        var visibility = await _capabilities.ForCurrentRequestAsync(ct);
        var created = await _getProduct.Handle(result.ProductId!.Value, ct);

        // The product was created, so this is only reachable if another request deleted it in
        // between - there is no product left to describe, which is what 404 says.
        return created is null
            ? NotFound()
            : CreatedAtAction(
                nameof(Get),
                new { id = created.Id },
                ProductRecordResponseMapper.ToResponse(created, visibility));
    }

    /// <summary>
    /// The one shape a refused master product selection is published in (issue #1051): <c>409</c>
    /// with the stable <c>code</c> beside the sentence, in the <c>ProblemDetails</c> shape every other
    /// handled refusal in this application uses - the <c>plan_required</c> refusal's own shape, with
    /// <c>message</c> kept beside the standard <c>detail</c> because the existing frontend error
    /// handling reads it.
    ///
    /// <para>The code and the sentence are both the Domain rule's; this method only writes them into
    /// a response. It is a conflict rather than a <c>400</c> because the submitted values are valid
    /// and what changed is the shared catalogue they were chosen against - the client's two ways on
    /// are to choose again or to resubmit with no selection, and the code is how it tells which
    /// happened.</para>
    /// </summary>
    private ObjectResult MasterProductSelectionConflict(string code, string message)
    {
        var problemDetails = new ProblemDetails
        {
            Title = "The selected master product is no longer available",
            Detail = message,
            Status = StatusCodes.Status409Conflict,
        };
        problemDetails.Extensions["traceId"] = Activity.Current?.Id ?? HttpContext.TraceIdentifier;
        problemDetails.Extensions["message"] = message;
        problemDetails.Extensions["code"] = code;

        return new ObjectResult(problemDetails)
        {
            StatusCode = StatusCodes.Status409Conflict,
            ContentTypes = { "application/problem+json" },
        };
    }

    /// <summary>
    /// Deletes a product, when it may be deleted at all.
    ///
    /// <para><strong>A product with history is retired, not deleted</strong> (issue #736, parent #329
    /// decision P2). Its stock movements and machine stock counts would be erased with it, and its
    /// purchase lines, supplier order lines, sales and costing records would make the database refuse
    /// the delete with a message written for a developer, so
    /// <c>Inventory.Domain.Products.ProductDeletionPolicy</c> refuses it first and says what is in
    /// the way. A product the business's sales provider names is refused for a different reason: the
    /// next catalogue import would create it again. In both cases <c>IsActive</c> is how a product is
    /// taken out of use, and nothing is written.</para>
    /// </summary>
    /// <response code="204">The product was deleted.</response>
    /// <response code="404">No such product in this business.</response>
    /// <response code="409">
    /// The refusal message: what refers to the product, or which provider manages it.
    /// </response>
    [HttpDelete("{id:long}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Delete(long id, CancellationToken ct)
    {
        var attempt = await _deleteProduct.Handle(id, ct);
        return attempt.Outcome switch
        {
            ProductWriteOutcome.Succeeded => NoContent(),
            ProductWriteOutcome.Refused => Conflict(attempt.Refusal),
            _ => NotFound(),
        };
    }

    /// <summary>
    /// The product's configured GST rule (issue #430). It is its own resource rather than a field on
    /// the catalogue response because the product payload - and every nested product snapshot a
    /// purchase or supplier-order response carries - is a pinned API contract; the reasoning is on
    /// the persisted <c>GstRule</c> property itself and in docs/architecture.md § Product and
    /// supplier GST rules.
    /// </summary>
    [HttpGet("{id:long}/gst-rule")]
    public async Task<ActionResult<ProductGstRuleResponse>> GetGstRule(long id, CancellationToken ct)
    {
        var rule = await _getProductGstRule.Handle(id, ct);
        return rule is null ? NotFound() : Ok(new ProductGstRuleResponse(id, rule.Value));
    }

    /// <summary>
    /// Sets the product's GST rule. Configuration only: it reclassifies no purchase line or charge,
    /// and changes no cost, costing quantity, inventory value or stock movement.
    /// </summary>
    [HttpPut("{id:long}/gst-rule")]
    public async Task<IActionResult> SetGstRule(long id, ProductGstRuleDto dto, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(dto);

        var result = await _setProductGstRule.Handle(id, dto.GstRule, ct);
        return result.Outcome switch
        {
            GstRuleUpdateOutcome.Success => NoContent(),
            GstRuleUpdateOutcome.NotFound => NotFound(),
            _ => BadRequest(result.ValidationError),
        };
    }

    /// <summary>
    /// How many of this business's products currently carry no GST rule (issue #1076) - the scope
    /// the Products list's "Set GST rule in bulk" action asks the operator to confirm. It persists
    /// nothing at all.
    ///
    /// <para>It takes no parameter: no product, no filter, no page, no sort and no business, which
    /// is the caller's own resolved from their membership. The count covers the whole catalogue,
    /// active and inactive products alike, so the page's search, category and status filters change
    /// it in no way.</para>
    ///
    /// <para><b>It is a <c>POST</c> although it writes nothing</b>, for the reason the historical
    /// GST classification preview is one: its answer is the count the apply below is authorised
    /// against, and a cached <c>GET</c> response would hand a caller a confirmation for a catalogue
    /// it never read. A read-only support session and a role preview are refused by their own
    /// central method rules in consequence, which is the intended answer for a confirmation step of
    /// a write.</para>
    /// </summary>
    /// <response code="200">The eligible product count.</response>
    [HttpPost("gst-rule/bulk-preview")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public async Task<ActionResult<BulkProductGstRulePreview>> PreviewBulkGstRule(CancellationToken ct) =>
        Ok(await _previewBulkProductGstRule.Handle(ct));

    /// <summary>
    /// Sets one GST rule on every product of this business that carries none (issue #1076), as one
    /// transaction, and reports how many products were configured.
    ///
    /// <para>Configuration only, exactly as the single-product resource above is: it reclassifies no
    /// purchase line or charge, changes no cost, costing quantity, inventory value, stock movement
    /// or supplier rule, and creates, retires and deletes no product. A product with an explicit
    /// Taxable or GST-free rule is never touched - including by a change to the rule it already
    /// carries - because only "no rule" is eligible.</para>
    ///
    /// <para>The body carries the target rule and the eligible count the operator confirmed, and
    /// nothing else: it cannot name a business, a product or a filter. The count is re-read and
    /// compared inside the write's own transaction, so a catalogue that moved in between is refused
    /// rather than silently applied to a set nobody approved.</para>
    /// </summary>
    /// <response code="200">The rule that was set and how many products took it.</response>
    /// <response code="400">
    /// The target is not Taxable or GST-free, or the request carried no confirmed count. Nothing is
    /// written.
    /// </response>
    /// <response code="409">
    /// The eligible count changed after the confirmation. Nothing is written; preview again.
    /// </response>
    [HttpPost("gst-rule/bulk")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<BulkProductGstRuleApplied>> SetBulkGstRule(
        [FromBody] SetBulkProductGstRuleRequest request, CancellationToken ct) =>
        Ok(await _setBulkProductGstRule.Handle(request, ct));

    /// <summary>
    /// Changes the Low Stock Threshold and Restock To of a list of this business's products in one
    /// confirmed step (issue #1406), all or nothing, and reports how many products changed.
    ///
    /// <para>It writes those two settings and <c>UpdatedAt</c>, and only for the items whose values
    /// differ from the stored ones. The name, SKU, description, unit label, category, active state,
    /// GST rule, price tracking, stock quantities, costs and inventory value are untouched, no stock
    /// movement or order is recorded, and the reorder calculation itself is unchanged - what these two
    /// settings <em>mean</em> is still <c>ProductReorderPolicy</c>'s.</para>
    ///
    /// <para>The body carries items and nothing else: it cannot name a business, a filter or a page.
    /// Each item carries the two values the client read the product as, and those are compared with the
    /// stored ones inside the write's own transaction, so a product somebody else changed in between
    /// refuses the whole batch rather than being silently overwritten.</para>
    ///
    /// <para>It needs no capability of its own: the controller's existing <c>Inventory.Operate</c> is
    /// the capability <see cref="Update"/> already writes these two settings under. A read-only support
    /// session and a Super Admin's role preview refuse it by their own central method rules, because it
    /// is a <c>POST</c>.</para>
    /// </summary>
    /// <response code="200">The batch was applied, with the number of products that changed.</response>
    /// <response code="400">
    /// The request or one of its items was refused, with every refused product and the rule's own
    /// sentence for it under <c>refusedItems</c>: no items, more than the cap, a product named twice,
    /// an item missing a value, a pair <c>ProductRestockPolicy</c> refuses, or a product this business
    /// cannot change - one it does not have, another business's, or one of its own that is retired, all
    /// three with the same sentence. Nothing was written.
    /// </response>
    /// <response code="409">
    /// At least one product's stored settings are not the ones the client read, with each conflicting
    /// product and its current two values under <c>conflicts</c>. Nothing was written; read them again
    /// and resubmit.
    /// </response>
    [HttpPost("reorder-settings/bulk")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<ProductReorderSettingsBulkAppliedResponse>> SetBulkReorderSettings(
        [FromBody] ProductReorderSettingsBulkRequest request, CancellationToken ct)
    {
        // A missing element is passed on as a missing item rather than read: JSON can put null in an
        // array whatever the element type says, and the rules - including the one that refuses an
        // absent item - are the Domain policy's, not this boundary's.
        List<ProductReorderSettingsItem?>? items = request?.Items is null
            ? null
            : [.. request.Items.Select(item =>
                item is null
                    ? null
                    : new ProductReorderSettingsItem(
                        item.ProductId,
                        item.ExpectedLowStockThreshold,
                        item.ExpectedRestockTo,
                        item.LowStockThreshold,
                        item.RestockTo))];

        var result = await _setBulkProductReorderSettings.Handle(
            new SetBulkProductReorderSettingsRequest(items), ct);

        return result.Outcome switch
        {
            BulkProductReorderSettingsOutcome.Refused => ProblemResponse(
                BulkProductReorderSettingsResponseMapper.ToRefusalProblem(result.Rejection, HttpContext),
                StatusCodes.Status400BadRequest),
            BulkProductReorderSettingsOutcome.Conflicted => ProblemResponse(
                BulkProductReorderSettingsResponseMapper.ToConflictProblem(result.Conflicts, HttpContext),
                StatusCodes.Status409Conflict),
            _ => Ok(new ProductReorderSettingsBulkAppliedResponse(result.ChangedCount)),
        };
    }

    /// <summary>
    /// A prepared problem document as the response, in the one content type this application's other
    /// handled refusals use.
    /// </summary>
    private static ObjectResult ProblemResponse(ProblemDetails problemDetails, int statusCode) =>
        new(problemDetails)
        {
            StatusCode = statusCode,
            ContentTypes = { "application/problem+json" },
        };

    /// <summary>
    /// Which of the business's products have supplier prices tracked, and where each one has got to
    /// (issue #938, parent #817) - the catalogue listing's "Tracked" column.
    ///
    /// <para>It takes no parameter at all: no filter, no page, no sort, and no business, which is the
    /// caller's own resolved from their membership. Each entry carries a product id and a status and
    /// nothing else, and the list holds only this business's mappings, because the central tenant
    /// query filters match none of any other's.</para>
    ///
    /// <para>Its own resource rather than two fields on the catalogue payload, for the reason the
    /// product's GST rule is one: that payload - and every nested product snapshot a purchase or
    /// supplier-order response carries - is a pinned API contract.</para>
    /// </summary>
    [HttpGet("price-tracking")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public async Task<ActionResult<IEnumerable<TrackedProductResponse>>> PriceTracking(CancellationToken ct)
    {
        var tracked = await _listTrackedProducts.Handle(ct);

        return Ok(tracked
            .Select(product => new TrackedProductResponse(product.ProductId, product.Status))
            .ToList());
    }

    /// <summary>
    /// Where one product has got to in the shared supplier price catalogue (issue #938): whether this
    /// business tracks it, the mapping's status, the search text it holds, and - only while it is
    /// matched - the master product's name and size.
    ///
    /// <para><strong>The matched description is a read of a platform table from a business endpoint,
    /// and it is bounded by the review of this issue</strong>: the master product's name and size, and
    /// nothing else. It says nothing about any other business, because a master product is a fact
    /// about a brand's product and carries no business identity at all - which is what makes "the
    /// business never sees which other businesses track the same product" true by construction rather
    /// than by filtering. See docs/architecture.md § Tenant ownership.</para>
    ///
    /// <para>It also publishes the eligibility answer the switch needs - <c>canTrack</c> and
    /// <c>trackRefusal</c>, decided by the one
    /// <c>Inventory.Domain.PriceCatalogue.ProductPriceTrackingPolicy</c> that refuses the write - so
    /// the form never words the unit-label rule a second time. The same shape as the product's own
    /// <c>canDelete</c>/<c>deletionRefusal</c>. Those two fields are also what explains a mapping
    /// suspended into <c>awaitingProductDetails</c> because the product's own name or unit label can
    /// no longer be searched for: that mapping names no master product, is sent to no collector, and
    /// resumes when the product is corrected.</para>
    /// </summary>
    /// <response code="200">The product's tracking state, tracked or not.</response>
    /// <response code="404">No such product in this business.</response>
    [HttpGet("{id:long}/price-tracking")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ProductPriceTrackingResponse>> GetPriceTracking(
        long id, CancellationToken ct)
    {
        var state = await _getProductPriceTracking.Handle(id, ct);

        return state is null ? NotFound() : Ok(ToResponse(state));
    }

    /// <summary>
    /// Turns the "Track supplier prices" switch on or off for one product (issue #938).
    ///
    /// <para>On creates this business's own mapping with status <c>requested</c>, copying the
    /// product's <c>Name</c> and unit label as the search text (the owner's decision of 27 October
    /// 2026); off removes that mapping and nothing else - no master product, supplier listing or price
    /// is touched, and no other business's mapping is reachable to touch.</para>
    ///
    /// <para>It needs no capability of its own: the controller's existing <c>Inventory.Operate</c> is
    /// the product-edit capability this issue names, and deciding which of its products a business
    /// wants priced is the same day-to-day catalogue work as the rest of this controller. A read-only
    /// support session and a Super Admin's role preview refuse it by their own method rules
    /// (<c>SupportSessionAccessPolicy</c>, <c>RolePreviewPolicy</c>), not by anything written
    /// here - the same way the supplier "Not used" switch and the "Available to add" add are
    /// refused.</para>
    ///
    /// <para>Both directions are idempotent: a product already tracked, and one already untracked,
    /// answer <c>204</c> as well, because the switch states an intention and a double click, a second
    /// tab or a retried request must not need a different answer.</para>
    /// </summary>
    /// <response code="204">The switch is in the state asked for.</response>
    /// <response code="400">
    /// The product may not be tracked, with the rule's own sentence: its unit label is blank or the
    /// generic default. Nothing is written.
    /// </response>
    /// <response code="404">No such product in this business.</response>
    [HttpPut("{id:long}/price-tracking")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> SetPriceTracking(
        long id, ProductPriceTrackingDto dto, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(dto);

        var result = await _setProductPriceTracking.Handle(id, dto.Tracked, ct);

        return result.Outcome switch
        {
            ProductPriceTrackingWriteOutcome.ProductNotFound => NotFound(),
            ProductPriceTrackingWriteOutcome.Refused => BadRequest(RefusalProblem(result.Refusal!)),
            _ => NoContent(),
        };
    }

    /// <summary>
    /// The business lookup of the shared master products (issue #1049, parent #817): what a member
    /// who may create products searches to find the product they are about to add, with the Name and
    /// unit label to fill the form in with.
    ///
    /// <para><strong>It declares no capability of its own.</strong> The controller's existing
    /// <c>Inventory.Operate</c> is the capability that creates a product here, and looking a product
    /// up in order to create it is the same day-to-day catalogue work - so this is the same
    /// authorization class as <see cref="Create"/> and no platform-admin policy, marker or new class
    /// is involved. A caller whose business does not resolve is refused by that policy exactly as the
    /// create is, never answered with an unfiltered lookup; and because it is a <c>GET</c> it is
    /// readable in a read-only support session and in a role preview by those features' own method
    /// rules, which is the same central rule that refuses the create as a <c>POST</c>.</para>
    ///
    /// <para><strong>It is a member-facing read of a platform table, and its field set is the
    /// reviewed limit</strong> (the owner's decision of 1 November 2026): per master product the id,
    /// the brand, the name, the size and the two prefill values, and nothing else at all - no
    /// normalised key, no instants, no supplier listing, no observed price, no match suggestion and
    /// no mapping. Nothing about any other business can appear in it, because a master product
    /// carries no business identity and the one table behind this read holds none; see
    /// docs/architecture.md § Tenant ownership.</para>
    ///
    /// <para><strong>It changes nothing.</strong> No master product is created or corrected by a
    /// lookup - that is the Super Admin's work (#1024 and #928) - and no mapping, product or price is
    /// written. Linking a created product to one of these is issue #1051's, and the Name autocomplete
    /// that calls this is issue #1052's.</para>
    /// </summary>
    /// <param name="q">
    /// What to look for, matched against the brand or the name without regard to case. Required, and
    /// bounded by <c>MasterProductSuggestionPaging</c>: at least 2 characters and at most 200.
    /// </param>
    /// <param name="page">Which page of the matches, counting from one. Absent is the first.</param>
    /// <param name="pageSize">
    /// How many per page. Absent is 10, and more than 20 is served as 20 - the server's decision, and
    /// the size actually served is in the answer.
    /// </param>
    /// <param name="ct">The request's cancellation token.</param>
    /// <response code="200">The bounded page of matches, in the server's fixed order.</response>
    /// <response code="400">
    /// The search term is absent, blank, shorter than 2 characters or longer than 200, with the
    /// rule's own sentence. Nothing is read.
    /// </response>
    [HttpGet("master-product-suggestions")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<MasterProductSuggestionPageResponse>> MasterProductSuggestions(
        [FromQuery] string? q,
        [FromQuery] int? page,
        [FromQuery] int? pageSize,
        CancellationToken ct)
    {
        var suggestions = await _suggestMasterProducts.Handle(
            new MasterProductSuggestionQuery(q, page, pageSize),
            ct);

        return Ok(new MasterProductSuggestionPageResponse(
            suggestions.Products
                .Select(master => new MasterProductSuggestionResponse(
                    master.Id,
                    master.Brand,
                    master.Name,
                    master.SizeValue,
                    MasterProductPolicy.SizeUnitCode(master.SizeUnit),
                    master.ProductName,
                    master.UnitLabel))
                .ToList(),
            suggestions.Page,
            suggestions.PageSize,
            suggestions.HasMore));
    }

    /// <summary>
    /// The tracking state as this controller publishes it, with the size unit written as the code
    /// <c>MasterProductPolicy</c> defines rather than as an enum member name.
    /// </summary>
    private static ProductPriceTrackingResponse ToResponse(ProductPriceTrackingState state) =>
        new(
            state.ProductId,
            state.Tracked,
            state.Status,
            state.SearchName,
            state.UnitLabel,
            state.MasterProduct is { } master
                ? new MatchedMasterProductResponse(
                    master.Name,
                    master.SizeValue,
                    MasterProductPolicy.SizeUnitCode(master.SizeUnit))
                : null,
            state.CanTrack,
            state.TrackRefusal);

    /// <summary>
    /// A refusal of the request itself rather than of a field the caller filled in: a product whose
    /// unit label is not one supplier prices can be searched for by (issue #938). It carries the
    /// sentence in <c>detail</c> and in the <c>message</c> extension, the same shape
    /// <see cref="DomainExceptionHandler"/> produces for a domain validation failure, so the existing
    /// client error handling reads it without a second convention.
    /// </summary>
    private static ProblemDetails RefusalProblem(string message)
    {
        var problem = new ProblemDetails
        {
            Title = DomainExceptionHandler.ValidationTitle,
            Detail = message,
            Status = StatusCodes.Status400BadRequest,
        };
        problem.Extensions["message"] = message;
        return problem;
    }
}
