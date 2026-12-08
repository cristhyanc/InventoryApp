using System.Diagnostics;
using Inventory.Domain.Products;
using InventoryApi.DTOs;
using InventoryApi.Http;
using Microsoft.AspNetCore.Mvc;

namespace InventoryApi.Adapters.Mapping;

/// <summary>
/// Projects a reorder-settings batch's three answers onto HTTP (issue #1406): the applied count, the
/// refusal that names each product it could not change, and the conflict that names each product
/// whose stored settings are not the ones the caller read.
///
/// <para>Both refusals are <see cref="ProblemDetails"/> in the shape every other handled refusal in
/// this application publishes - <c>DomainExceptionHandler</c>'s titles, <c>detail</c> with
/// <c>message</c> beside it because the existing frontend error handling reads it, and a stable
/// <c>code</c> as the master-product selection conflict carries one - with the per-product list in one
/// extension. The list is what the issue requires: every failing product, not only the first, so an
/// operator correcting one row per round trip is not the workflow this endpoint replaces.</para>
///
/// <para>Every sentence here is the Domain's; this mapper only decides where in a response each one
/// goes. The <c>code</c> values are the transport's own vocabulary, because a stable string a client
/// branches on is a transport fact.</para>
/// </summary>
public static class BulkProductReorderSettingsResponseMapper
{
    /// <summary>The <c>code</c> of a batch refused for its request or for one of its items.</summary>
    public const string RefusedCode = "reorder_settings_items_refused";

    /// <summary>The <c>code</c> of a batch refused because the stored settings moved.</summary>
    public const string ConflictCode = "reorder_settings_changed";

    /// <summary>
    /// The refusal as a <c>400</c> problem document: every refused product with the rule's own
    /// sentence, under <c>refusedItems</c>.
    ///
    /// <para><c>detail</c> is the request's own refusals when it has any - no items, too many items, an
    /// item that is not there - because those are about the request rather than about a product; it is
    /// the Domain's summary sentence otherwise, with the products beside it.</para>
    /// </summary>
    public static ProblemDetails ToRefusalProblem(
        BulkProductReorderSettingsRejection rejection, HttpContext httpContext)
    {
        ArgumentNullException.ThrowIfNull(rejection);
        ArgumentNullException.ThrowIfNull(httpContext);

        var message = rejection.Request.Count > 0
            ? string.Join(" ", rejection.Request)
            : BulkProductReorderSettingsPolicy.RefusedSummaryMessage;

        var problem = Problem(
            DomainExceptionHandler.ValidationTitle,
            message,
            StatusCodes.Status400BadRequest,
            RefusedCode,
            httpContext);

        problem.Extensions["refusedItems"] = rejection.Items
            .Select(refusal => new ProductReorderSettingsBulkRefusedItemResponse(
                refusal.ProductId, refusal.Message))
            .ToList();

        return problem;
    }

    /// <summary>
    /// The conflict as a <c>409</c> problem document: every product whose stored settings are not the
    /// ones the caller read, with the two values it carries now, under <c>conflicts</c>. It is a
    /// conflict rather than a <c>400</c> because the submitted values are valid and what changed is
    /// the state they were chosen against - the client's way on is to read the products again.
    /// </summary>
    public static ProblemDetails ToConflictProblem(
        IReadOnlyList<ProductReorderSettingsConflict> conflicts, HttpContext httpContext)
    {
        ArgumentNullException.ThrowIfNull(conflicts);
        ArgumentNullException.ThrowIfNull(httpContext);

        var problem = Problem(
            DomainExceptionHandler.ConflictTitle,
            BulkProductReorderSettingsPolicy.ConflictMessage,
            StatusCodes.Status409Conflict,
            ConflictCode,
            httpContext);

        problem.Extensions["conflicts"] = conflicts
            .Select(conflict => new ProductReorderSettingsBulkConflictResponse(
                conflict.ProductId, conflict.LowStockThreshold, conflict.RestockTo))
            .ToList();

        return problem;
    }

    private static ProblemDetails Problem(
        string title, string message, int status, string code, HttpContext httpContext)
    {
        var problem = new ProblemDetails
        {
            Title = title,
            Detail = message,
            Status = status,
        };
        problem.Extensions["traceId"] = Activity.Current?.Id ?? httpContext.TraceIdentifier;
        problem.Extensions["message"] = message;
        problem.Extensions["code"] = code;

        return problem;
    }
}
