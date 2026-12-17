using System.Reflection;
using Inventory.Application.Access;
using InventoryApi.Auth;
using InventoryApi.Auth.PlatformAdmin;
using InventoryApi.Auth.PriceCollector;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Routing;
using Microsoft.Identity.Web.Resource;
using Xunit;

namespace InventoryApi.Tests.Architecture;

/// <summary>
/// Every endpoint declares how it is authorized, and there are exactly six ways to do it
/// (issue #525, one slice of #502; the fifth added by issue #924, the sixth by issue #1425).
///
/// <para>The reason this test exists is the failure mode it removes. Before capability policies, an
/// endpoint that declared nothing beyond <c>[Authorize]</c> was reachable by every active member of
/// a business, and a <em>new</em> endpoint that declared nothing was reachable the same way - open
/// by default, and invisibly so, because nothing in the diff said "this is open". This test turns
/// that into a build failure: an action that is in none of the six classes below, and whose
/// controller is not on the pending list, fails here until the same pull request classifies it.</para>
///
/// <para>The six classes, which are the complete set:</para>
/// <list type="number">
///   <item><b>A capability policy.</b> <c>[RequireCapability(...)]</c> on the action or its
///   controller. This is what a business endpoint normally is.</item>
///   <item><b>The platform-admin surface.</b> <c>PlatformAdminPolicy</c> <em>and</em>
///   <see cref="PlatformDiagnosticsEndpointAttribute"/> together (issue #336). Both are required:
///   the marker alone grants nothing and the policy alone would not be eligible for the membership
///   bypass. It held only the read-only diagnostics API until issue #544 added the Super Admin's
///   business directory and its two decisions - the same class, the same marker and the same
///   policy, which is the point: a write-capable platform surface is not a fifth way to be
///   authorized.</item>
///   <item><b>The membership-not-required family.</b>
///   <see cref="MembershipNotRequiredEndpointAttribute"/> on an endpoint named in
///   <see cref="MembershipNotRequiredAllowlist"/> below (issue #523). The allowlist lives here so
///   that taking the exemption is a reviewed change.</item>
///   <item><b><c>GET /api/me/access</c>.</b> One endpoint, named explicitly: a member must be able
///   to ask what they may do whatever role they hold, so it can carry no capability of its own
///   without becoming unanswerable for somebody. It still requires authentication, the delegated
///   scope and a membership.</item>
///   <item><b>The price collector surface.</b> <see cref="PriceCollectorPolicy"/> <em>and</em>
///   <see cref="PriceCollectorEndpointAttribute"/> together, on an endpoint named in
///   <see cref="PriceCollectorAllowlist"/> below (issue #924). It is the fifth class because it is
///   the first caller that is not a person: an app-only Entra token, pinned to one tenant and one
///   client application, carrying the <c>PriceCollector.Run</c> application role and <em>no</em>
///   delegated scope at all. None of the four classes above can express that - each of them requires
///   <c>[RequiredScope("access_as_user")]</c>, which a token with no <c>scp</c> can never satisfy,
///   and the capability and platform-admin classes both answer a question about a <em>person</em>
///   (which role do they hold, are they the configured administrator) that has no answer here. It is
///   recorded in this test and in docs/architecture.md § Capability authorization together, which is
///   what the fourth class's remarks said a fifth would have to be: a reviewed boundary decision made
///   in both places, never a kind that quietly appears.</item>
///   <item><b>The public customer feedback surface.</b> <c>[AllowAnonymous]</c> <em>and</em>
///   <see cref="PublicFeedbackEndpointAttribute"/> together, on an endpoint named in
///   <see cref="PublicFeedbackAllowlist"/> below (issue #1425, the repository owner's decision D1 of
///   14 December 2026). It is the sixth class because its caller is a member of the public with no
///   account at all, which none of the five above can express: each of them requires an
///   authenticated caller. It is the only anonymous surface in the API, it is closed - two routes,
///   both <c>POST</c> - and any other <c>[AllowAnonymous]</c> endpoint fails the build. Recorded here
///   and in docs/architecture.md § Public customer feedback endpoints together.</item>
/// </list>
///
/// <para>The classes are mutually exclusive, which is asserted rather than assumed: an endpoint
/// that answered to two of them would have two authorization stories and no single reviewable
/// one.</para>
///
/// <para>Issue #525 left the Manager- and Owner-only controllers on a temporary
/// <c>PendingClassification</c> list. Issue #526 classified all twelve of them and deleted that
/// list, so the rule below holds for every action on every controller with no exception. There is
/// no list to add a controller to, and no such list may be reintroduced: a new endpoint fails the
/// build until the same pull request decides what it requires.</para>
/// </summary>
public class EndpointAuthorizationClassificationTests
{
    /// <summary>
    /// Every endpoint allowed to skip the membership requirement, as its route template - class 3,
    /// and the reviewed allowlist issue #523 introduced. Adding a line here is the exemption
    /// itself: the marker is what makes an authenticated caller stop being the caller of
    /// <em>one</em> business's API, so it may only ever be given to an endpoint that answers a fact
    /// about the caller's own identity and no business data at all.
    ///
    /// <para><c>api/me/account-state</c> (issue #523) reports the caller's own account state and
    /// never another business's name or id.</para>
    ///
    /// <para><c>api/invites/redeem</c> (issue #532) is the reviewed second entry, and the first one
    /// that <em>writes</em>. What it writes is the caller's own membership and the invite that
    /// granted it, and it serves no business data in either direction: the request carries only the
    /// invite token, the response carries only the role the caller now holds, and every refusal is
    /// one of two fixed sentences that name no business. The business it writes in is taken from the
    /// invite row the token identified - never from the request - which is why the invite table is
    /// structurally non-tenant-owned (docs/architecture.md § Invite redemption). It is still a
    /// denied-scope request: it reads nothing tenant-owned through <c>AppDbContext</c>.</para>
    ///
    /// <para><c>api/onboarding/business-applications</c> (issue #541) is the reviewed third entry,
    /// and the addition issue #507 was expected to make. It serves no existing business's data in
    /// either direction: the request carries only the details of the business being applied for, the
    /// response carries only that application's own name, status and submission instant - never a
    /// business id - and every refusal is a fixed sentence that names no business. What it writes is
    /// a new <c>Pending</c> business and the caller's own Owner membership in it, both in the
    /// structurally non-tenant-owned tables, under the same denied scope
    /// (docs/architecture.md § Self-service business application). It is also the one entry behind a
    /// deployment flag: with <c>SelfServiceOnboarding:Enabled</c> off it answers <c>404</c>, which
    /// does not change its classification - a disabled endpoint still has to declare how it is
    /// authorized when it is on.</para>
    /// </summary>
    /// <remarks>
    /// Since issue #681 an entry is a route <em>and</em> an HTTP method. Matching by route alone made
    /// the exemption wider than the reviewed decision: adding, say, a <c>DELETE</c> on
    /// <c>api/invites/redeem</c> and marking it would have been classified as the allowlisted
    /// endpoint and let past the membership requirement without anybody deciding that. An exemption
    /// is granted to one endpoint, and an endpoint is a route and a method.
    /// </remarks>
    internal static readonly MembershipNotRequiredEndpoint[] MembershipNotRequiredAllowlist =
    [
        new("api/me/account-state", "GET"),
        new("api/invites/redeem", "POST"),
        new("api/onboarding/business-applications", "POST"),
    ];

    /// <summary>One allowlisted endpoint: the route template and the HTTP method together.</summary>
    internal sealed record MembershipNotRequiredEndpoint(string Route, string Method)
    {
        /// <inheritdoc />
        public override string ToString() => $"{Method} {Route}";
    }

    /// <summary>
    /// Every endpoint the price collector may reach, as its route template and method - class 5, and
    /// the reviewed allowlist issue #924 introduced.
    ///
    /// <para>Adding a line here is the exemption itself, for the same reason the list above is: the
    /// collector marker is what makes an authenticated caller stop being a person acting in one
    /// business's API, so it may only ever be given to an endpoint that serves the shared price
    /// catalogue and no business's own data. <c>GET api/price-collector/work</c> is the first entry
    /// and serves a work list that carries no business id, business name, business product id or
    /// price (docs/architecture.md § Collector work list).</para>
    ///
    /// <para>The other three are issue #937's results surface, reviewed on that issue: a collector
    /// submits what it read, finishes one search, and closes its run. Each of them is the same kind
    /// of entry as the first - every request and every response is about the shared catalogue, a
    /// supplier's shelf and the run's own issued work, and none of them carries a business id, a
    /// business name, a business product id or anything a business owns in either direction
    /// (docs/architecture.md § Collector results). They write six platform tables and nothing
    /// tenant-owned, under the same denied <c>BusinessScope</c>.</para>
    ///
    /// <para>The fifth is issue #941's matches endpoint, reviewed on that issue: the collector says
    /// what it thinks each waiting <em>key</em> is, and the backend decides. Its request and its
    /// response are about product descriptions - a folded search key, a master product id, a
    /// suggestion id - and carry no business id, business name, business product id or even a count of
    /// the mappings a match moved, which would be a count of the businesses tracking the product. It
    /// is the one collector endpoint that writes anything tenant-owned, and what it may write is three
    /// columns and an instant of a price-tracking mapping, inside the narrow matching window
    /// <c>BusinessOwnershipEnforcer</c> bounds (docs/architecture.md § Collector product
    /// matching).</para>
    /// </summary>
    internal static readonly PriceCollectorEndpoint[] PriceCollectorAllowlist =
    [
        new("api/price-collector/work", "GET"),
        new("api/price-collector/results", "POST"),
        new("api/price-collector/matches", "POST"),
        new("api/price-collector/work-items/{workItemId:long}/outcome", "POST"),
        new("api/price-collector/runs/{runId:long}/complete", "POST"),
    ];

    /// <summary>One allowlisted collector endpoint: the route template and the HTTP method together.</summary>
    internal sealed record PriceCollectorEndpoint(string Route, string Method)
    {
        /// <inheritdoc />
        public override string ToString() => $"{Method} {Route}";
    }

    /// <summary>
    /// Every anonymous endpoint, as its route template and method - class 6, and the closed allowlist
    /// issue #1425 introduced under the repository owner's decision D1 of 14 December 2026. Exactly
    /// these two: a member of the public looks up which machine a sticker's link is for, and sends
    /// feedback about it. Both carry the token in the JSON body and answer nothing a business owns
    /// beyond the link's own public label (docs/architecture.md § Public customer feedback
    /// endpoints). Adding a line here is a new owner decision on its own issue, never a local
    /// choice.
    /// </summary>
    internal static readonly PublicFeedbackEndpoint[] PublicFeedbackAllowlist =
    [
        new("api/public/feedback/lookup", "POST"),
        new("api/public/feedback/submissions", "POST"),
    ];

    /// <summary>One allowlisted anonymous endpoint: the route template and the HTTP method together.</summary>
    internal sealed record PublicFeedbackEndpoint(string Route, string Method)
    {
        /// <inheritdoc />
        public override string ToString() => $"{Method} {Route}";
    }

    /// <summary>
    /// Class 4: the one endpoint that is its own class. It is named rather than marked, because a
    /// marker would be a mechanism somebody could reuse - and it is named by route <em>and</em>
    /// method (issue #681), so a second action added at this route would be classified on its own
    /// merits rather than inheriting this one's exemption.
    /// </summary>
    private const string OwnAccessRoute = "api/me/access";

    private const string OwnAccessMethod = "GET";

    /// <summary>
    /// The five maintenance data-repair controllers (issue #526). They are named here so the test
    /// below can state the rule they share: every action of a repair surface - preview, dry run and
    /// apply alike - requires <see cref="Capability.DataRepair"/> and nothing weaker. A preview
    /// reads exactly the financial history its apply rewrites, so a role that may not run the
    /// repair may not project it either.
    /// </summary>
    private static readonly string[] DataRepairControllers =
    [
        "HistoricalGstClassificationController",
        "InventoryCostRepairsController",
        "InventoryCostTransitionsController",
        "NayaxSaleTimestampRepairsController",
        "SaleCostingController",
    ];

    private static readonly Assembly ApiAssembly = typeof(Program).Assembly;

    /// <summary>
    /// Every public instance method a controller offers, <strong>inherited ones included</strong>
    /// (issue #681). <c>DeclaredOnly</c> was the original filter, and it meant an action declared on
    /// a base controller in this assembly - a shape nothing stops a future controller from using -
    /// was invisible to every rule below: the derived controller routed it, and no rule asked what
    /// it required. <see cref="IsDeclaredOnAnApiController"/> is what keeps the framework's own
    /// <c>ControllerBase</c> members out of the result instead.
    /// </summary>
    private const BindingFlags ActionCandidates = BindingFlags.Public | BindingFlags.Instance;

    /// <summary>How an endpoint declares its authorization. Exactly six, and no "other".</summary>
    private enum EndpointClass
    {
        CapabilityPolicy,
        PlatformDiagnostics,
        MembershipNotRequired,
        OwnAccess,
        PriceCollector,
        PublicFeedback,
    }

    #region Every endpoint is classified

    /// <summary>
    /// The rule itself: every action on every controller is in one of the six classes, with no
    /// exception and no pending list (issue #526 removed the last one). A new endpoint therefore
    /// cannot default to "every member may call it" - the build fails until somebody decides what
    /// it requires.
    /// </summary>
    [Fact]
    public void Every_endpoint_declares_one_of_the_six_authorization_classes()
    {
        var unclassified = Endpoints()
            .Where(endpoint => ClassesOf(endpoint).Count == 0)
            .Select(endpoint => $"{endpoint.Controller.Name}.{endpoint.Method.Name} ({endpoint.Route})")
            .Order(StringComparer.Ordinal)
            .ToArray();

        Assert.True(
            unclassified.Length == 0,
            "Every endpoint must declare how it is authorized: a capability policy "
                + "([RequireCapability]), the platform diagnostics policy plus its marker, the "
                + "reviewed membership-not-required marker, GET api/me/access, or the price "
                + "collector policy plus its marker on an allowlisted collector route, or the public "
                + "feedback marker with [AllowAnonymous] on an allowlisted public route. An endpoint "
                + "that declares none of them is reachable by every active member of its business, "
                + "which is what issue #502 exists to end (AGENTS.md § Architecture rules, "
                + "docs/architecture.md § Capability authorization). Unclassified endpoint(s): "
                + $"{string.Join(", ", unclassified)}.");
    }

    /// <summary>
    /// The classes do not overlap. Two authorization stories on one endpoint would mean no single
    /// reviewable answer to "who may call this", and in the diagnostics case specifically it is how
    /// a business capability could become a second way into a cross-business surface.
    /// </summary>
    [Fact]
    public void No_endpoint_is_in_more_than_one_class()
    {
        var ambiguous = Endpoints()
            .Select(endpoint => (endpoint, Classes: ClassesOf(endpoint)))
            .Where(classified => classified.Classes.Count > 1)
            .Select(classified =>
                $"{classified.endpoint.Controller.Name}.{classified.endpoint.Method.Name} "
                    + $"({string.Join(" + ", classified.Classes.Order())})")
            .Order(StringComparer.Ordinal)
            .ToArray();

        Assert.True(
            ambiguous.Length == 0,
            "An endpoint must be in exactly one authorization class. Offending endpoint(s): "
                + $"{string.Join(", ", ambiguous)}.");
    }

    /// <summary>
    /// The recognised classes are exactly six. A seventh would be a new way for an endpoint to be
    /// authorized, which is a boundary decision to be made here and in docs/architecture.md
    /// together rather than a kind that quietly appears - which is exactly how the fifth arrived
    /// (issue #924, under the owner's reviewed design on parent #817) and how the sixth did (issue
    /// #1425, the owner's decision D1).
    /// </summary>
    [Fact]
    public void Exactly_six_classes_are_recognised()
    {
        Assert.Equal(
            [
                EndpointClass.CapabilityPolicy,
                EndpointClass.PlatformDiagnostics,
                EndpointClass.MembershipNotRequired,
                EndpointClass.OwnAccess,
                EndpointClass.PriceCollector,
                EndpointClass.PublicFeedback,
            ],
            Enum.GetValues<EndpointClass>());
    }

    #endregion

    #region Class 1: a capability policy

    /// <summary>
    /// A capability endpoint declares a capability and nothing weaker. It keeps <c>[Authorize]</c>
    /// and the delegated scope - a capability is an additional requirement, never a replacement for
    /// authentication - and it may not carry <c>[AllowAnonymous]</c>.
    /// </summary>
    [Fact]
    public void A_capability_endpoint_still_requires_authentication_and_the_delegated_scope()
    {
        foreach (var endpoint in Endpoints().Where(endpoint => ClassesOf(endpoint).Contains(EndpointClass.CapabilityPolicy)))
        {
            Assert.True(
                HasAttribute<AuthorizeAttribute>(endpoint),
                $"{endpoint.Route} declares a capability without requiring authentication.");
            Assert.True(
                HasAttribute<RequiredScopeAttribute>(endpoint),
                $"{endpoint.Route} declares a capability without requiring the delegated scope.");
            Assert.False(
                HasAttribute<AllowAnonymousAttribute>(endpoint),
                $"{endpoint.Route} declares a capability and allows anonymous callers.");
        }
    }

    /// <summary>
    /// Controllers reference capabilities, not roles. A <c>BusinessRole</c> named at the HTTP
    /// boundary would be a second, local answer to "may this member do that?" beside the one
    /// <c>RoleCapabilities</c> table - and the one that drifts, because it is the one
    /// <c>GET /api/me/access</c> does not read.
    /// </summary>
    [Fact]
    public void No_controller_names_a_business_role()
    {
        var offenders = ApiAssembly.GetTypes()
            .Where(type => type.Name.EndsWith("Controller", StringComparison.Ordinal))
            .SelectMany(controller => controller
                .GetCustomAttributes()
                .Concat(controller.GetMethods(ActionCandidates)
                    .Where(IsDeclaredOnAnApiController)
                    .SelectMany(method => method.GetCustomAttributes()))
                .SelectMany(attribute => attribute.GetType().GetProperties()
                    .Where(property => property.PropertyType == typeof(Inventory.Domain.Tenancy.BusinessRole))
                    .Select(property => $"{controller.Name} -> {attribute.GetType().Name}.{property.Name}")))
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal)
            .ToArray();

        Assert.True(
            offenders.Length == 0,
            "A controller must declare a capability, never a role: which roles hold a capability is "
                + "Inventory.Application.Access.RoleCapabilities's single answer, and the same one "
                + "GET /api/me/access reports (docs/architecture.md § Capability authorization). "
                + $"Offending declaration(s): {string.Join(", ", offenders)}.");
    }

    /// <summary>
    /// Every capability an endpoint declares is a declared capability with a registered policy
    /// name. The attribute refuses an undeclared value at construction, so this is the standing
    /// proof that the refusal is in force rather than a rule only its own test exercises.
    /// </summary>
    [Fact]
    public void Every_declared_capability_is_part_of_the_published_vocabulary()
    {
        var declared = Endpoints()
            .SelectMany(CapabilitiesOf)
            .Distinct()
            .ToArray();

        Assert.NotEmpty(declared);
        Assert.All(declared, capability => Assert.Contains(capability, Capabilities.All));
        Assert.All(
            declared,
            capability => Assert.StartsWith(
                CapabilityPolicy.NamePrefix,
                CapabilityPolicy.Name(capability),
                StringComparison.Ordinal));
    }

    /// <summary>
    /// The capabilities issue #525 applies, as the issue lists them, read back from the endpoints
    /// themselves. It is the acceptance criterion in one place: a later change that moved an
    /// endpoint to another capability, or dropped one, fails here rather than only in the per-role
    /// API tests.
    /// </summary>
    [Theory]
    [InlineData("api/dashboard/summary", "GET", Capability.DashboardView)]
    [InlineData("api/business/current", "GET", Capability.DashboardView)]
    [InlineData("api/pick-list", "GET", Capability.PickListView)]

    // The pick list's batch refill (issue #743). It is a stock write, so it declares
    // Inventory.Operate on the action beside the controller's PickList.View; requirements
    // accumulate, so it needs both and the read's rule is unchanged. Both rows are asserted, which
    // is what would fail if a later change moved the write onto the read's capability alone.
    [InlineData("api/pick-list/refills", "POST", Capability.PickListView)]
    [InlineData("api/pick-list/refills", "POST", Capability.InventoryOperate)]
    [InlineData("api/Products", "GET", Capability.InventoryOperate)]
    [InlineData("api/Products/{id:long}", "PUT", Capability.InventoryOperate)]
    [InlineData("api/Products/{id:long}/gst-rule", "PUT", Capability.InventoryOperate)]
    // Issue #1076's bulk GST rule change declares no capability of its own either: it is the same
    // configuration as the single-product rule above, on the same controller, so it is the same
    // class and the same capability. Both rows are asserted because the confirmation step is as
    // restricted as the write it authorises.
    [InlineData("api/Products/gst-rule/bulk-preview", "POST", Capability.InventoryOperate)]
    [InlineData("api/Products/gst-rule/bulk", "POST", Capability.InventoryOperate)]
    // Issue #1406's batch reorder-settings change declares no capability of its own either: the two
    // settings it writes are two of the fields the product edit above writes, on the same controller,
    // so it is the same class and the same capability rather than a new one for a batch.
    [InlineData("api/Products/reorder-settings/bulk", "POST", Capability.InventoryOperate)]
    [InlineData("api/products/{productId:long}/inventory-count/apply", "POST", Capability.InventoryOperate)]
    // Issue #1049's business lookup of the shared master products declares no capability of its own
    // either: looking a product up in order to create it is the same catalogue work as the create
    // below, so it is the same class and the same capability rather than a platform-admin policy or
    // a sixth class. Asserted here because it is a member-facing read of a platform table, and what
    // decides who may make it is exactly this row.
    [InlineData("api/Products/master-product-suggestions", "GET", Capability.InventoryOperate)]
    [InlineData("api/Categories", "GET", Capability.InventoryOperate)]

    // The manual catalogue write surface (issue #736): maintaining the catalogue is the same
    // day-to-day inventory work as refilling from it, so it declares the capability the catalogue
    // reads already declare rather than introducing one.
    [InlineData("api/Products", "POST", Capability.InventoryOperate)]
    [InlineData("api/Products/{id:long}", "DELETE", Capability.InventoryOperate)]
    [InlineData("api/Categories", "POST", Capability.InventoryOperate)]
    [InlineData("api/Categories/{id:long}", "PUT", Capability.InventoryOperate)]
    [InlineData("api/Categories/{id:long}", "DELETE", Capability.InventoryOperate)]
    [InlineData("api/products/{productId:long}/stock", "POST", Capability.InventoryOperate)]
    [InlineData("api/stock-history", "GET", Capability.InventoryOperate)]
    [InlineData("api/Machines", "GET", Capability.InventoryOperate)]
    [InlineData("api/Machines/{id:long}/sync-restock", "POST", Capability.InventoryOperate)]

    // The business's own machine records (issue #740): recording the machines you refill is the same
    // day-to-day inventory work as refilling them, so this surface declares the capability the fleet
    // reads already declare rather than introducing one. Which also means a read-only support
    // session is refused every write here by the central GET/HEAD rule of issue #551.
    [InlineData("api/local-machines", "GET", Capability.InventoryOperate)]
    [InlineData("api/local-machines", "POST", Capability.InventoryOperate)]
    [InlineData("api/local-machines/{id:long}", "GET", Capability.InventoryOperate)]
    [InlineData("api/local-machines/{id:long}", "PUT", Capability.InventoryOperate)]
    [InlineData("api/local-machines/{id:long}/deactivate", "POST", Capability.InventoryOperate)]
    [InlineData("api/local-machines/{id:long}/reactivate", "POST", Capability.InventoryOperate)]
    // Deleting a machine added by mistake (issue #896) is the same surface and the same capability:
    // it may only remove a machine nothing refers to, so it is not a stronger power than the create
    // it undoes.
    [InlineData("api/local-machines/{id:long}", "DELETE", Capability.InventoryOperate)]
    // A machine's customer feedback link (issue #1411) hangs off the same resource and capability
    // (the repository owner's decision D3 of 14 December 2026); a support session may read it and
    // is refused every write by the same central rule.
    [InlineData("api/local-machines/{machineId:long}/feedback-link", "GET", Capability.InventoryOperate)]
    [InlineData("api/local-machines/{machineId:long}/feedback-link", "PUT", Capability.InventoryOperate)]
    [InlineData("api/local-machines/{machineId:long}/feedback-link/disable", "POST", Capability.InventoryOperate)]
    [InlineData("api/local-machines/{machineId:long}/feedback-link/rotate", "POST", Capability.InventoryOperate)]

    // Provider machine linking (issue #742): the join between the two machine resources above. It
    // declares the same capability both of them do - deciding which machine a provider number means
    // is the same day-to-day inventory work as recording the machine or refilling it - so no role
    // gains or loses a surface, and the read-only support session is refused both writes by the
    // central GET/HEAD rule rather than by a check of its own.
    [InlineData("api/machine-link-review", "POST", Capability.InventoryOperate)]
    [InlineData("api/machine-link-review/apply", "POST", Capability.InventoryOperate)]
    [InlineData("api/Sites", "GET", Capability.InventoryOperate)]
    // The light site list (issue #841) is the same read as the site list above, with the per-machine
    // stock and revenue left out, so it declares the same capability rather than a weaker one: a
    // site's id and name are no more public than the row they were taken from.
    [InlineData("api/Sites/list", "GET", Capability.InventoryOperate)]
    [InlineData("api/purchases", "POST", Capability.PurchasingOperate)]
    [InlineData("api/purchases/{id:int}/file", "GET", Capability.PurchasingOperate)]
    // Issue #976's "add a document" declares no capability of its own: the controller's existing
    // Purchasing.Operate is the capability recording the purchase already needs, because attaching
    // the receipt for a purchase you may record is the same purchasing work. Which also means a
    // read-only support session and a role preview are refused it by the central GET/HEAD rules.
    [InlineData("api/purchases/{id:int}/file", "POST", Capability.PurchasingOperate)]
    [InlineData("api/SupplierOrders", "POST", Capability.PurchasingOperate)]
    [InlineData("api/Suppliers", "GET", Capability.PurchasingOperate)]
    [InlineData("api/Suppliers/{id:int}/gst-defaults", "PUT", Capability.SuppliersManageGstDefaults)]
    public void The_listed_endpoints_declare_the_capability_the_issue_assigns_them(
        string route,
        string httpMethod,
        Capability capability) =>
        Assert.Contains(capability, CapabilitiesOf(Endpoint(route, httpMethod)));

    /// <summary>
    /// The capabilities issue #526 applies to the Manager- and Owner-only surfaces, as that issue
    /// lists them, read back from the endpoints themselves. Like the row set above it is the
    /// acceptance criterion in one place, so a later change that moved a repair onto a weaker
    /// capability, or put a report on the import capability, fails here and not only in the
    /// per-role API tests.
    ///
    /// <para><c>api/nayax-sales-sync</c> and <c>api/data-quality/...</c> are the two endpoints the
    /// issue says follow the page that calls them. The sync is called by the home Dashboard before
    /// it loads Sites and Machines (issue #187), so it takes the Dashboard's own capability. No page
    /// calls the catalogue reconciliation at all, so it takes the Owner-only capability for the
    /// Nayax integration it reports on - see docs/architecture.md § Capability authorization on the
    /// Manager and Owner endpoints.</para>
    /// </summary>
    [Theory]
    [InlineData("api/operating-expenses", "GET", Capability.ExpensesManage)]
    [InlineData("api/operating-expenses", "POST", Capability.ExpensesManage)]
    [InlineData("api/operating-expenses/{id:int}", "GET", Capability.ExpensesManage)]
    [InlineData("api/operating-expenses/{id:int}", "PUT", Capability.ExpensesManage)]
    [InlineData("api/operating-expenses/{id:int}", "DELETE", Capability.ExpensesManage)]
    [InlineData("api/operating-expenses/{id:int}/attachment", "GET", Capability.ExpensesManage)]
    [InlineData("api/reports/bookkeeping", "GET", Capability.ReportsView)]
    [InlineData("api/reports/dashboard", "GET", Capability.ReportsView)]
    [InlineData("api/reports/transactions", "GET", Capability.ReportsView)]
    [InlineData("api/reports/{report}/export", "GET", Capability.ReportsView)]
    // The catalogue import, which is the catalogue review since issue #739: starting and applying
    // one is running the import, decided row by row, so both carry the import capability. Resolving
    // the sales a link explains is Owner-only, because it replays cost history (issue #738).
    [InlineData("api/catalogue-review", "POST", Capability.ImportsRun)]
    [InlineData("api/catalogue-review/apply", "POST", Capability.ImportsRun)]
    [InlineData("api/catalogue-review/unresolved-sales/apply", "POST", Capability.DataRepair)]
    // Issue #1352's Dashboard read of what the import has left to do. Its only action is "open
    // Import products", so it carries the capability that opens it: being told the import has work
    // waiting is of no use to a role that may not run the import.
    [InlineData("api/catalogue-review/attention", "GET", Capability.ImportsRun)]
    [InlineData("api/imports/nayax-sales", "POST", Capability.ImportsRun)]
    // Issue #1304's uploaded Nayax sales history: uploading one is running the import, and the read
    // that reports what the background job made of it is readable by exactly the members who may run
    // it - the same capability as the normal sales file upload above, which is what the issue asks
    // for.
    [InlineData("api/imports/nayax-sales-history", "POST", Capability.ImportsRun)]
    [InlineData("api/imports/nayax-sales-history/jobs", "GET", Capability.ImportsRun)]
    // Issue #1354's Dashboard sales history reminder: its only action is to open the sales file
    // import, so reading it and dismissing it carry the capability that runs that import.
    [InlineData("api/imports/sales-history-reminder", "GET", Capability.ImportsRun)]
    [InlineData("api/imports/sales-history-reminder/dismiss", "POST", Capability.ImportsRun)]
    // Issue #1149's uploaded Nayax reimbursement report ZIP: uploading one is running the import, and
    // the two reads that report what became of one are readable by exactly the members who may run it.
    [InlineData("api/imports/reimbursement-report", "POST", Capability.ImportsRun)]
    [InlineData("api/imports/reimbursement-report/jobs", "GET", Capability.ImportsRun)]
    [InlineData("api/imports/reimbursement-report/jobs/{jobId:int}", "GET", Capability.ImportsRun)]
    [InlineData("api/site-commissions", "GET", Capability.SiteCommissionsManage)]
    [InlineData("api/site-commissions/agreements", "GET", Capability.SiteCommissionsManage)]
    [InlineData("api/site-commissions/agreements", "POST", Capability.SiteCommissionsManage)]
    // Issue #1254's end-agreement action. Ending an agreement is the same capability as adding one -
    // a Manager and an Owner may both do it - because it only ever narrows an agreement: no date it
    // used to cover moves onto a different rate.
    [InlineData("api/site-commissions/agreements/{agreementId:int}/end", "POST", Capability.SiteCommissionsManage)]
    [InlineData("api/settings/nayax-processing-fee-rates", "GET", Capability.IntegrationManage)]
    [InlineData("api/settings/nayax-processing-fee-rates", "POST", Capability.IntegrationManage)]
    [InlineData("api/data-quality/nayax-catalog-reconciliation", "GET", Capability.IntegrationManage)]
    [InlineData("api/settings/nayax-connection/test", "POST", Capability.IntegrationManage)]
    // Issue #537. Save and re-test configure the whole business's integration, like the test above;
    // the status read is the connection banner every member sees, so it carries Dashboard.View.
    [InlineData("api/settings/nayax-connection/save", "POST", Capability.IntegrationManage)]
    [InlineData("api/settings/nayax-connection/retest", "POST", Capability.IntegrationManage)]
    [InlineData("api/settings/nayax-connection/status", "GET", Capability.DashboardView)]
    [InlineData("api/nayax-sales-sync", "POST", Capability.DashboardView)]
    [InlineData("api/inventory-cost-attention", "GET", Capability.DashboardView)]
    [InlineData("api/admin/inventory-cost-repair/preview", "POST", Capability.DataRepair)]
    [InlineData("api/admin/inventory-cost-repair/apply", "POST", Capability.DataRepair)]
    [InlineData("api/admin/inventory-cost-transition/preview", "POST", Capability.DataRepair)]
    [InlineData("api/admin/inventory-cost-transition/apply-all", "POST", Capability.DataRepair)]
    [InlineData("api/admin/historical-gst-classification/preview", "POST", Capability.DataRepair)]
    [InlineData("api/admin/historical-gst-classification/apply", "POST", Capability.DataRepair)]
    [InlineData("api/admin/nayax-sale-timestamp-repair/preview", "POST", Capability.DataRepair)]
    [InlineData("api/admin/nayax-sale-timestamp-repair/apply", "POST", Capability.DataRepair)]
    [InlineData("api/sale-costing/backfill", "POST", Capability.DataRepair)]
    [InlineData("api/sale-costing/nayax-cost-backfill/dry-run", "POST", Capability.DataRepair)]
    [InlineData("api/sale-costing/nayax-cost-backfill/apply", "POST", Capability.DataRepair)]
    public void The_manager_and_owner_endpoints_declare_the_capability_issue_526_assigns_them(
        string route,
        string httpMethod,
        Capability capability)
    {
        // Asked over every action at the route rather than one, because two of them have a JSON and
        // a multipart overload on the same route and verb - and both of those are endpoints a
        // caller can reach, so both have to declare it.
        var endpoints = EndpointsAt(route, httpMethod);

        Assert.NotEmpty(endpoints);
        Assert.All(endpoints, endpoint => Assert.Contains(capability, CapabilitiesOf(endpoint)));
    }

    /// <summary>
    /// The member management surface of issue #533 and the invite links of issue #531, read back
    /// off their routes. Every action needs <c>Members.Manage</c>, which #328's table gives to an
    /// Owner alone - the two reads included, because the member list is the roster the changes are
    /// made from and carries every member's display name and email address, and the invite list is
    /// the record of who was offered access to the business. A later change that put either read on
    /// a weaker capability "so a Manager can see the team" fails here.
    /// </summary>
    [Theory]
    [InlineData("api/members", "GET")]
    [InlineData("api/members/{membershipId:int}/role", "PUT")]
    [InlineData("api/members/{membershipId:int}/revoke", "POST")]
    [InlineData("api/members/{membershipId:int}/reinstate", "POST")]
    [InlineData("api/members/invites", "GET")]
    [InlineData("api/members/invites", "POST")]
    [InlineData("api/members/invites/{inviteId:int}/cancel", "POST")]
    public void Every_member_management_endpoint_requires_only_the_members_capability(
        string route,
        string httpMethod) =>
        Assert.Equal([Capability.MembersManage], CapabilitiesOf(Endpoint(route, httpMethod)));

    /// <summary>
    /// The Owner's business settings (issue #548). The read is listed beside the write deliberately:
    /// it reports the business's contact address, ABN and GST registration, so it is restricted with
    /// the write rather than following <c>GET api/business/current</c>'s <c>Dashboard.View</c> - and
    /// a later change that moved either of them onto a capability every member holds fails here.
    /// </summary>
    [Theory]
    [InlineData("api/business/settings", "GET", Capability.BusinessManage)]
    [InlineData("api/business/settings", "PUT", Capability.BusinessManage)]
    public void The_business_settings_endpoints_require_business_manage(
        string route,
        string httpMethod,
        Capability capability) =>
        Assert.Contains(capability, CapabilitiesOf(Endpoint(route, httpMethod)));

    /// <summary>
    /// The contrast that makes the row above meaningful: the two surfaces on the one business
    /// controller declare different capabilities, so the settings endpoints cannot have inherited
    /// the shell read's rule and the shell read cannot have been narrowed to an Owner's.
    /// </summary>
    [Fact]
    public void The_business_controllers_shell_read_and_settings_surfaces_declare_different_capabilities()
    {
        Assert.Equal(
            [Capability.DashboardView],
            CapabilitiesOf(Endpoint("api/business/current", "GET")));
        Assert.Equal(
            [Capability.BusinessManage],
            CapabilitiesOf(Endpoint("api/business/settings", "PUT")));
    }

    /// <summary>
    /// The plan catalogue of issue #970 is visible to every member, so it declares
    /// <c>Dashboard.View</c> - the capability every role and a support session hold - rather than a
    /// narrower one.
    /// </summary>
    [Fact]
    public void The_plan_catalogue_endpoint_declares_dashboard_view() =>
        Assert.Equal(
            [Capability.DashboardView],
            CapabilitiesOf(Endpoint("api/me/plan-catalogue", "GET")));

    /// <summary>
    /// A preview is as restricted as its apply. Every action of every data-repair controller
    /// requires <c>Data.Repair</c> and declares no second, weaker capability beside it: a preview
    /// and a dry run read exactly the financial history the apply rewrites, and for
    /// <c>api/sale-costing/nayax-cost-backfill</c> the difference between the two is a flag. A later
    /// change that put a preview on <c>Reports.View</c> to "let a Manager look" fails here.
    /// </summary>
    [Fact]
    public void Every_action_of_a_repair_controller_requires_only_the_data_repair_capability()
    {
        var repairs = Endpoints()
            .Where(endpoint => DataRepairControllers.Contains(endpoint.Controller.Name, StringComparer.Ordinal))
            .ToArray();

        Assert.Equal(DataRepairControllers.Length, repairs.Select(endpoint => endpoint.Controller.Name).Distinct(StringComparer.Ordinal).Count());
        foreach (var endpoint in repairs)
        {
            Assert.Equal([Capability.DataRepair], CapabilitiesOf(endpoint));
        }
    }

    /// <summary>
    /// The supplier GST-default read and edit are deliberately different: reading stays on
    /// <c>Purchasing.Operate</c>, so an Operator recording a purchase can see which classification
    /// it will be given, while the edit needs <c>Suppliers.ManageGstDefaults</c>. A later change
    /// that put the whole resource on one capability would quietly move one of them.
    /// </summary>
    [Fact]
    public void Reading_a_suppliers_gst_defaults_is_not_the_capability_that_edits_them()
    {
        var read = Endpoint("api/Suppliers/{id:int}/gst-defaults", "GET");
        var edit = Endpoint("api/Suppliers/{id:int}/gst-defaults", "PUT");

        Assert.Equal([Capability.PurchasingOperate], CapabilitiesOf(read));
        Assert.Equal(
            [Capability.PurchasingOperate, Capability.SuppliersManageGstDefaults],
            CapabilitiesOf(edit).Order().ToArray());
    }

    #endregion

    #region Class 3: the membership-not-required allowlist

    /// <summary>
    /// The marker appears on exactly the allowlisted endpoints - the reviewed exemption issue #523
    /// introduced, now folded into this test as class 3. Marking a new endpoint fails the build
    /// until the same pull request adds it here and a human sees it.
    /// </summary>
    [Fact]
    public void Only_allowlisted_endpoints_may_skip_the_membership_requirement()
    {
        var marked = Endpoints()
            .Where(HasMembershipNotRequiredMarker)
            .Select(endpoint => new MembershipNotRequiredEndpoint(endpoint.Route, endpoint.HttpMethod))
            .Select(entry => entry.ToString())
            .Order(StringComparer.Ordinal)
            .ToArray();

        Assert.Equal(
            MembershipNotRequiredAllowlist.Select(entry => entry.ToString()).Order(StringComparer.Ordinal),
            marked);
    }

    /// <summary>
    /// The allowlist is matched by method as well as route (issue #681). A marked endpoint at an
    /// allowlisted <em>route</em> but a different method is not the exemption that was reviewed, and
    /// is classified on its own merits - which for a marker-only endpoint means not classified at
    /// all, and so a build failure.
    /// </summary>
    [Fact]
    public void An_allowlisted_route_does_not_exempt_a_different_method_on_it()
    {
        var reviewed = MembershipNotRequiredAllowlist[0];
        var sameRouteAnotherMethod = reviewed with { Method = "DELETE" };

        Assert.DoesNotContain(sameRouteAnotherMethod, MembershipNotRequiredAllowlist);
        Assert.Contains(reviewed, MembershipNotRequiredAllowlist);

        // Every entry names a method, so no entry can mean "every method at this route".
        Assert.All(
            MembershipNotRequiredAllowlist,
            entry => Assert.False(string.IsNullOrWhiteSpace(entry.Method)));
    }

    #endregion

    #region Class 2 and 4 keep their boundaries

    /// <summary>
    /// The platform diagnostics surface is both halves together, and it declares no business
    /// capability. <c>PlatformAdminPolicy</c> is satisfied by a configured Entra <c>(tid, oid)</c>
    /// pair that is deliberately not a membership row - so a capability on that surface would be
    /// unsatisfiable for the only caller it exists for, and a diagnostics endpoint that also
    /// declared one would be inviting a business role into a cross-business path.
    /// </summary>
    [Fact]
    public void The_diagnostics_surface_declares_both_halves_and_no_capability()
    {
        var diagnostics = Endpoints().Where(HasPlatformDiagnosticsMarker).ToArray();

        Assert.NotEmpty(diagnostics);
        foreach (var endpoint in diagnostics)
        {
            Assert.True(
                HasPlatformAdminPolicy(endpoint),
                $"{endpoint.Route} carries the diagnostics marker without the platform-admin policy.");
            Assert.Empty(CapabilitiesOf(endpoint));
        }
    }

    /// <summary>
    /// The class-2 surface, endpoint by endpoint, as the five issues that created it list them: the
    /// read-only diagnostics API of #336, the Super Admin's business directory and decisions of
    /// #544, its lifecycle transitions and member release of #545, the support-session control
    /// endpoints of #550 - which are class 2 for the same reasons and are reached as the
    /// administrator themselves, never through the support-session header - and the platform supplier
    /// presets of #848, which name no business at all. It is kept beside the rule
    /// above because the rule would still pass if one of these routes quietly moved to a capability
    /// policy - and a platform-admin endpoint on a business capability would be unsatisfiable for the
    /// only caller it exists for, while a business role would have become a second way into a
    /// cross-business path.
    /// </summary>
    [Theory]
    [InlineData("api/admin/diagnostics/access", "GET")]
    [InlineData("api/admin/diagnostics/query", "POST")]
    [InlineData("api/super-admin/businesses", "GET")]
    [InlineData("api/super-admin/businesses/pending-count", "GET")]
    [InlineData("api/super-admin/businesses/{businessId:int}/approve", "POST")]
    [InlineData("api/super-admin/businesses/{businessId:int}/reject", "POST")]
    [InlineData("api/super-admin/businesses/{businessId:int}/deactivate", "POST")]
    [InlineData("api/super-admin/businesses/{businessId:int}/reactivate", "POST")]
    [InlineData("api/super-admin/businesses/{businessId:int}/members", "GET")]
    [InlineData("api/super-admin/businesses/{businessId:int}/members/{membershipId:int}/release", "POST")]
    [InlineData("api/super-admin/support-sessions/{businessId:int}", "POST")]
    [InlineData("api/super-admin/support-sessions/active", "GET")]
    [InlineData("api/super-admin/support-sessions/active/end", "POST")]
    [InlineData("api/super-admin/supplier-presets", "GET")]
    [InlineData("api/super-admin/supplier-presets", "POST")]
    [InlineData("api/super-admin/supplier-presets/{id:int}", "PUT")]
    // Issue #928's review of the shared price catalogue: the one authority that may confirm, correct
    // or refuse a supplier listing, match a waiting product, or confirm or undo an automatic match.
    // Class 2 again - one class, one marker, one policy - and not a sixth class.
    [InlineData("api/super-admin/price-catalogue-review", "GET")]
    [InlineData("api/super-admin/price-catalogue-review/listings/{supplierListingId:long}/decision", "POST")]
    [InlineData("api/super-admin/price-catalogue-review/matches", "POST")]
    [InlineData("api/super-admin/price-catalogue-review/automatic-matches/{suggestionId:long}/confirm", "POST")]
    [InlineData("api/super-admin/price-catalogue-review/automatic-matches/{suggestionId:long}/undo", "POST")]
    // And issue #1051's undo of a match a business made itself, which is the same authority deciding
    // the same four columns of the same mappings: class 2 on the same controller, same marker, same
    // policy - a business's own selection is reviewed here or nowhere.
    [InlineData("api/super-admin/price-catalogue-review/business-selections/undo", "POST")]
    // Issue #1023's view of the shared catalogue's master products: the searchable, paged listing and
    // one product with its supplier listings. Class 2 again - the same marker and the same policy as
    // the review beside it.
    [InlineData("api/super-admin/master-products", "GET")]
    [InlineData("api/super-admin/master-products/{id:long}", "GET")]
    // And issue #1024's management of that catalogue: adding a master product and correcting one.
    // Class 2 again, on the same controller and therefore under the same marker and policy - the
    // second and last writer of MasterProducts, beside the review above, and no sixth class.
    [InlineData("api/super-admin/master-products", "POST")]
    [InlineData("api/super-admin/master-products/{id:long}", "PUT")]
    // Issue #1101's Nayax SQS sender identity: which AWS IAM user sends one business's sales to the
    // shared queue. Class 2 again - the same marker and the same policy - and deliberately only two
    // routes, because removing a sender is the PUT's own audited update rather than a DELETE.
    [InlineData("api/super-admin/businesses/{businessId:int}/nayax-sqs-sender", "GET")]
    [InlineData("api/super-admin/businesses/{businessId:int}/nayax-sqs-sender", "PUT")]
    // Issue #1164's monthly receipt-scan count on one business. Class 2 again - the same marker and
    // the same policy - and deliberately one route and one method, because looking at what a
    // business has spent cannot change it. The route is named purchase-scan, never receipt-scan, by
    // issue #127's published-vocabulary rule.
    [InlineData("api/super-admin/businesses/{businessId:int}/purchase-scan-usage", "GET")]
    public void The_platform_admin_endpoints_are_class_two_and_nothing_else(string route, string httpMethod)
    {
        var endpoint = Endpoint(route, httpMethod);

        Assert.Equal([EndpointClass.PlatformDiagnostics], ClassesOf(endpoint));
        Assert.True(HasPlatformDiagnosticsMarker(endpoint));
        Assert.True(HasPlatformAdminPolicy(endpoint));
        Assert.Empty(CapabilitiesOf(endpoint));
        Assert.False(HasMembershipNotRequiredMarker(endpoint));

        // Platform authority is an additional requirement on a delegated API call, never a
        // replacement for one, so the ordinary authentication and scope requirements stay.
        Assert.True(HasAttribute<AuthorizeAttribute>(endpoint));
        Assert.True(HasAttribute<RequiredScopeAttribute>(endpoint));
        Assert.False(HasAttribute<AllowAnonymousAttribute>(endpoint));
    }

    /// <summary>
    /// <c>GET api/me/access</c> is its own class and must stay that way: it carries no capability,
    /// no marker and no named policy, only the requirements every business endpoint carries. A
    /// member who may not call it cannot be told what they may call.
    /// </summary>
    [Fact]
    public void The_own_access_endpoint_carries_no_capability_and_no_marker()
    {
        var endpoint = Endpoint(OwnAccessRoute, "GET");

        Assert.Empty(CapabilitiesOf(endpoint));
        Assert.False(HasMembershipNotRequiredMarker(endpoint));
        Assert.False(HasPlatformDiagnosticsMarker(endpoint));
        Assert.True(HasAttribute<AuthorizeAttribute>(endpoint));
        Assert.True(HasAttribute<RequiredScopeAttribute>(endpoint));
        Assert.False(HasAttribute<AllowAnonymousAttribute>(endpoint));
    }

    #endregion

    #region Class 5: the price collector surface (issue #924)

    /// <summary>
    /// The collector surface is both halves together, on an allowlisted route, and it declares
    /// neither a capability nor the delegated scope.
    ///
    /// <para>Each of those absences is a rule rather than an omission. A capability is a business
    /// role's power and the collector holds no role in any business, so a capability here would be
    /// unsatisfiable for the only caller the surface exists for - and would invite a business role onto
    /// a cross-business path, which is the same reason the platform-admin surface declares none.
    /// <c>[RequiredScope("access_as_user")]</c> is a <em>delegated</em> scope, and an app-only token
    /// carries no <c>scp</c> at all: requiring one would make the surface permanently
    /// unreachable.</para>
    /// </summary>
    [Fact]
    public void The_collector_surface_declares_both_halves_and_neither_a_capability_nor_a_delegated_scope()
    {
        var collector = Endpoints().Where(HasPriceCollectorMarker).ToArray();

        Assert.NotEmpty(collector);
        foreach (var endpoint in collector)
        {
            Assert.True(
                HasPriceCollectorPolicy(endpoint),
                $"{endpoint.Route} carries the collector marker without the collector policy.");
            Assert.True(
                IsPriceCollectorAllowlisted(endpoint),
                $"{endpoint.Route} carries the collector marker and is not on the reviewed "
                    + "collector allowlist in this test.");
            Assert.Empty(CapabilitiesOf(endpoint));
            Assert.False(HasAttribute<RequiredScopeAttribute>(endpoint));
            Assert.False(HasAttribute<AllowAnonymousAttribute>(endpoint));
            Assert.False(HasPlatformDiagnosticsMarker(endpoint));
            Assert.False(HasMembershipNotRequiredMarker(endpoint));
        }
    }

    /// <summary>
    /// The collector policy appears only on marked endpoints, which is the other direction of the
    /// rule above: the policy alone would be an endpoint nothing lets past the membership requirement,
    /// and the marker alone grants nothing at all.
    /// </summary>
    [Fact]
    public void The_collector_policy_appears_only_on_marked_collector_endpoints() =>
        Assert.All(
            Endpoints().Where(HasPriceCollectorPolicy),
            endpoint => Assert.True(
                HasPriceCollectorMarker(endpoint),
                $"{endpoint.Route} carries the collector policy without the collector marker."));

    /// <summary>
    /// The class-5 surface, endpoint by endpoint, as issue #924 lists it. It is kept beside the rule
    /// above because that rule would still pass if the one collector route quietly moved to a
    /// capability policy - and a collector endpoint on a business capability would be unreachable by
    /// the only caller it exists for, while a business role would have become a way into a
    /// cross-business surface.
    /// </summary>
    [Theory]
    [InlineData("api/price-collector/work", "GET")]
    [InlineData("api/price-collector/results", "POST")]
    [InlineData("api/price-collector/matches", "POST")]
    [InlineData("api/price-collector/work-items/{workItemId:long}/outcome", "POST")]
    [InlineData("api/price-collector/runs/{runId:long}/complete", "POST")]
    public void The_collector_endpoints_are_class_five_and_nothing_else(string route, string httpMethod)
    {
        var endpoint = Endpoint(route, httpMethod);

        Assert.Equal([EndpointClass.PriceCollector], ClassesOf(endpoint));
        Assert.True(HasPriceCollectorMarker(endpoint));
        Assert.True(HasPriceCollectorPolicy(endpoint));
        Assert.Empty(CapabilitiesOf(endpoint));

        // Authentication is still required, and it is required through the collector's own scheme:
        // naming the scheme is what keeps the app-only path on this route and off every other
        // endpoint in the API.
        Assert.True(HasAttribute<AuthorizeAttribute>(endpoint));
        Assert.Contains(
            PriceCollectorBearerScheme.Name,
            AuthorizeAttributesOf(endpoint)
                .Select(authorize => authorize.AuthenticationSchemes)
                .Where(schemes => schemes is not null)
                .SelectMany(schemes => schemes!.Split(',', StringSplitOptions.TrimEntries)));
    }

    /// <summary>
    /// The collector allowlist is matched by method as well as route, like the membership-not-required
    /// one (issue #681's rule applied to the new class): an exemption belongs to one endpoint, and a
    /// second action at the same route is a second endpoint.
    /// </summary>
    [Fact]
    public void An_allowlisted_collector_route_does_not_exempt_a_different_method_on_it()
    {
        var reviewed = PriceCollectorAllowlist[0];

        Assert.DoesNotContain(reviewed with { Method = "POST" }, PriceCollectorAllowlist);
        Assert.Contains(reviewed, PriceCollectorAllowlist);
        Assert.All(
            PriceCollectorAllowlist,
            entry => Assert.False(string.IsNullOrWhiteSpace(entry.Method)));
    }

    /// <summary>
    /// No endpoint outside the collector surface names the collector's authentication scheme. That is
    /// what makes the issue's second criterion structural rather than checked per endpoint: a route
    /// that does not name the scheme cannot be authenticated by it, so an app-only token presented
    /// anywhere else is refused by that endpoint's own scheme and its delegated-token rule.
    /// </summary>
    [Fact]
    public void No_other_endpoint_names_the_collector_authentication_scheme()
    {
        var offenders = Endpoints()
            .Where(endpoint => AuthorizeAttributesOf(endpoint).Any(authorize =>
                authorize.AuthenticationSchemes is { } schemes
                && schemes.Split(',', StringSplitOptions.TrimEntries)
                    .Contains(PriceCollectorBearerScheme.Name, StringComparer.Ordinal)))
            .Where(endpoint => !HasPriceCollectorMarker(endpoint))
            .Select(endpoint => $"{endpoint.HttpMethod} {endpoint.Route}")
            .Order(StringComparer.Ordinal)
            .ToArray();

        Assert.True(
            offenders.Length == 0,
            "Only the price collector surface may be authenticated by the collector's app-only "
                + "bearer scheme (issue #924, docs/architecture.md § Collector work list). Offending "
                + $"endpoint(s): {string.Join(", ", offenders)}.");
    }

    #endregion

    #region Class 6: the public customer feedback surface (issue #1425)

    /// <summary>
    /// The closed allowlist: the only endpoints that may be anonymous at all are the two public
    /// feedback routes, and both carry the marker. An <c>[AllowAnonymous]</c> anywhere else - on any
    /// other route, or another method of these two routes - fails here, whatever else it declares.
    /// </summary>
    [Fact]
    public void Only_the_two_allowlisted_public_feedback_routes_may_be_anonymous()
    {
        var anonymous = Endpoints()
            .Where(endpoint => HasAttribute<AllowAnonymousAttribute>(endpoint))
            .Select(endpoint => $"{endpoint.HttpMethod} {endpoint.Route}")
            .Order(StringComparer.Ordinal)
            .ToArray();

        Assert.Equal(
            PublicFeedbackAllowlist.Select(entry => entry.ToString()).Order(StringComparer.Ordinal),
            anonymous);
    }

    /// <summary>
    /// The marker and <c>[AllowAnonymous]</c> appear together and only together, and a marked
    /// endpoint declares nothing else: no capability, no policy, no scope and no other marker, so the
    /// surface has exactly one authorization story.
    /// </summary>
    [Fact]
    public void The_public_feedback_surface_declares_both_halves_and_nothing_else()
    {
        var marked = Endpoints().Where(HasPublicFeedbackMarker).ToArray();

        Assert.Equal(2, marked.Length);
        foreach (var endpoint in marked)
        {
            Assert.True(HasAttribute<AllowAnonymousAttribute>(endpoint));
            Assert.True(IsPublicFeedbackAllowlisted(endpoint), $"{endpoint.Route} is not on the reviewed public allowlist.");
            Assert.Empty(CapabilitiesOf(endpoint));
            Assert.Empty(AuthorizeAttributesOf(endpoint));
            Assert.False(HasAttribute<RequiredScopeAttribute>(endpoint));
            Assert.False(HasPlatformDiagnosticsMarker(endpoint));
            Assert.False(HasMembershipNotRequiredMarker(endpoint));
            Assert.False(HasPriceCollectorMarker(endpoint));
        }

        Assert.All(
            Endpoints().Where(endpoint => HasAttribute<AllowAnonymousAttribute>(endpoint)),
            endpoint => Assert.True(HasPublicFeedbackMarker(endpoint), $"{endpoint.Route} is anonymous without the public feedback marker."));
    }

    /// <summary>The class-6 surface, endpoint by endpoint, as issue #1425 lists it.</summary>
    [Theory]
    [InlineData("api/public/feedback/lookup", "POST")]
    [InlineData("api/public/feedback/submissions", "POST")]
    public void The_public_feedback_endpoints_are_class_six_and_nothing_else(string route, string httpMethod)
    {
        var endpoint = Endpoint(route, httpMethod);

        Assert.Equal([EndpointClass.PublicFeedback], ClassesOf(endpoint));
    }

    /// <summary>
    /// The public allowlist is matched by method as well as route (issue #681's rule): a <c>GET</c>
    /// on either route would put the token in a URL, and would be a second, unreviewed endpoint.
    /// </summary>
    [Fact]
    public void An_allowlisted_public_route_does_not_exempt_a_different_method_on_it()
    {
        Assert.All(PublicFeedbackAllowlist, entry => Assert.Equal("POST", entry.Method));
        Assert.DoesNotContain(PublicFeedbackAllowlist[0] with { Method = "GET" }, PublicFeedbackAllowlist);
    }

    #endregion

    #region Minimal APIs and inherited actions (issue #681)

    /// <summary>
    /// The only non-controller endpoint registrations this application is allowed to make, by the
    /// mapping call that makes them. Both are the anonymous health probes of issue #164, which serve
    /// no business data and resolve no business at all - they are deliberately outside the six
    /// classes, and that decision is recorded here.
    /// </summary>
    private static readonly string[] AllowedEndpointMappings = ["MapControllers", "MapHealthChecks"];

    /// <summary>
    /// Every mapping call a minimal API is registered with. <c>MapGroup</c> is in the list because a
    /// group is where a set of them would be hung.
    /// </summary>
    private static readonly string[] MinimalApiMappings =
    [
        "MapGet",
        "MapPost",
        "MapPut",
        "MapPatch",
        "MapDelete",
        "MapMethods",
        "MapGroup",
    ];

    /// <summary>
    /// The classification rules read controllers, so an endpoint registered as a minimal API would
    /// not be classified at all - and would not fail anything (issue #681). Rather than teach the
    /// reflection scan a second endpoint model, this makes introducing one a build failure: a
    /// minimal API is an endpoint, an endpoint must declare how it is authorized, and the six
    /// classes are declared with attributes on a controller action.
    ///
    /// <para>Checked against the source text, like
    /// <see cref="NayaxRetestCredentialBoundaryTests.No_ordinary_consumer_calls_the_gate_free_credential_read"/>
    /// and <see cref="TimeAcquisitionTests"/>: what has to be caught is a call, and a call is not
    /// something a type-level rule or an attribute scan can see.</para>
    /// </summary>
    [Fact]
    public void No_endpoint_is_registered_as_a_minimal_api()
    {
        var offenders = ApiSourceFiles()
            .SelectMany(path => File.ReadAllLines(path)
                .Select((line, index) => (Line: line, Number: index + 1))
                .Where(line => MinimalApiMappings.Any(mapping =>
                    line.Line.Contains($".{mapping}(", StringComparison.Ordinal)))
                .Select(line => $"{Path.GetFileName(path)}:{line.Number}"))
            .Order(StringComparer.Ordinal)
            .ToArray();

        Assert.True(
            offenders.Length == 0,
            "Every endpoint declares how it is authorized, and the six classes are declared with "
                + "attributes on a controller action - so this application registers no minimal API. "
                + "A minimal-API endpoint is invisible to the classification rules above and would "
                + "be reachable by every active member of its business with nothing in the diff "
                + "saying so (AGENTS.md § Architecture rules, docs/architecture.md § Capability "
                + $"authorization). Registration(s): {string.Join(", ", offenders)}. The only "
                + $"endpoint mappings this application makes are: {string.Join(", ", AllowedEndpointMappings)}.");
    }

    /// <summary>
    /// The companion fact, so the rule above is about this application rather than about a string
    /// that happens not to appear: the mappings that <em>are</em> made are exactly the reviewed ones.
    /// </summary>
    [Fact]
    public void The_only_endpoint_mappings_are_the_controllers_and_the_health_probes()
    {
        var mappings = ApiSourceFiles()
            .SelectMany(File.ReadAllLines)
            .SelectMany(line => AllowedEndpointMappings.Where(mapping =>
                line.Contains($".{mapping}(", StringComparison.Ordinal)))
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal)
            .ToArray();

        Assert.Equal(AllowedEndpointMappings.Order(StringComparer.Ordinal), mappings);
    }

    /// <summary>
    /// An action a controller <em>inherits</em> from a base controller in this assembly is scanned
    /// and classified like any other (issue #681). The scan used to read declared methods only, so
    /// such an action was routed by the derived controller and asked about by nothing.
    ///
    /// <para>This asserts the mechanism rather than a current controller, because no controller uses
    /// that shape today - which is exactly why the gap was invisible. The fixture below is a
    /// controller hierarchy of the banned shape, and what is asserted is that the scan's own filter
    /// sees the inherited action on the derived type.</para>
    /// </summary>
    [Fact]
    public void An_action_inherited_from_a_base_controller_is_scanned()
    {
        var fixtureAssembly = typeof(DerivedFixtureController).Assembly;
        var inherited = typeof(DerivedFixtureController)
            .GetMethods(ActionCandidates)
            .Where(method => IsDeclaredOnAControllerIn(method, fixtureAssembly))
            .Select(method => method.Name)
            .ToArray();

        // The base's action is reached through the derived controller, and the framework's own
        // ControllerBase members are not in the result.
        Assert.Contains(nameof(BaseFixtureController.InheritedAction), inherited);
        Assert.DoesNotContain("Ok", inherited);
        Assert.DoesNotContain("NotFound", inherited);
    }

    /// <summary>
    /// A controller with an action on its base, and the derived type that routes it. It is
    /// <c>abstract</c> plus a concrete derivation rather than two real controllers so that it
    /// declares no route and reaches no pipeline: what it exists for is the reflection shape.
    /// </summary>
    private abstract class BaseFixtureController : ControllerBase
    {
        [HttpGet("inherited")]
        public IActionResult InheritedAction() => Ok();
    }

    private sealed class DerivedFixtureController : BaseFixtureController;

    private static IEnumerable<string> ApiSourceFiles() =>
        Directory.EnumerateFiles(
                Path.Combine(BackendRoot, "InventoryApi"),
                "*.cs",
                SearchOption.AllDirectories)
            .Where(path => !path.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
            .Where(path => !path.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal));

    private static readonly string BackendRoot = FindBackendRoot();

    private static string FindBackendRoot()
    {
        var current = new DirectoryInfo(AppContext.BaseDirectory);
        while (current is not null && !Directory.Exists(Path.Combine(current.FullName, "InventoryApi")))
        {
            current = current.Parent;
        }

        return current?.FullName
            ?? throw new InvalidOperationException(
                "Could not locate the backend directory containing the InventoryApi project.");
    }

    #endregion

    #region There is no pending list

    /// <summary>
    /// The same rule as <see cref="Every_endpoint_declares_one_of_the_six_authorization_classes"/>,
    /// asked one controller at a time, which is what issue #525's pending list used to say and what
    /// issue #526 turned into a standing fact: every controller in the API is classified end to end.
    /// It is kept beside the per-endpoint rule because this is the failure message a reviewer wants
    /// - the controller to go and look at, not a list of action names - and because a controller
    /// half of whose actions declare a capability is a worse state than one where none do.
    /// </summary>
    [Fact]
    public void Every_controller_in_the_api_is_classified_end_to_end()
    {
        var controllers = Endpoints()
            .GroupBy(endpoint => endpoint.Controller.Name, StringComparer.Ordinal)
            .Where(group => group.Any(endpoint => ClassesOf(endpoint).Count == 0))
            .Select(group => $"{group.Key} ({group.Count(endpoint => ClassesOf(endpoint).Count == 0)} of "
                + $"{group.Count()} action(s) unclassified)")
            .Order(StringComparer.Ordinal)
            .ToArray();

        Assert.True(
            controllers.Length == 0,
            "Issue #526 removed the last temporary pending list, so every controller declares how "
                + "each of its actions is authorized and no list exists to add one to. Declare the "
                + "capability the endpoint needs (AGENTS.md § Architecture rules, "
                + "docs/architecture.md § Capability authorization on the Manager and Owner "
                + $"endpoints). Unclassified controller(s): {string.Join(", ", controllers)}.");
    }

    #endregion

    #region Reading the endpoints

    private sealed record ApiEndpoint(Type Controller, MethodInfo Method, string Route, string HttpMethod);

    /// <summary>
    /// Every action MVC would route: a public, declared instance method on a non-abstract
    /// controller that carries an HTTP method attribute. <c>[ApiController]</c> requires attribute
    /// routing, so an action without one is not reachable - and
    /// <see cref="No_public_controller_method_is_routed_without_an_http_method_attribute"/> proves
    /// no action escapes this list that way.
    /// </summary>
    private static List<ApiEndpoint> Endpoints() =>
        Controllers()
            .SelectMany(type => ActionCandidatesOf(type)
                .SelectMany(method => method.GetCustomAttributes<HttpMethodAttribute>()
                    .Select(http => new ApiEndpoint(
                        type,
                        method,
                        RouteOf(type, http),
                        http.HttpMethods.FirstOrDefault() ?? "GET"))))
            .ToList();

    private static IEnumerable<Type> Controllers() =>
        ApiAssembly.GetTypes()
            .Where(type => typeof(ControllerBase).IsAssignableFrom(type) && !type.IsAbstract);

    /// <summary>
    /// The methods of one controller that could be actions: its own and the ones it inherits from a
    /// controller in this assembly (issue #681), minus the ones MVC itself never routes.
    /// </summary>
    private static IEnumerable<MethodInfo> ActionCandidatesOf(Type controller) =>
        controller.GetMethods(ActionCandidates)
            .Where(IsDeclaredOnAnApiController)
            .Where(method => !method.IsSpecialName)
            // [NonAction] is MVC's own "this is not an endpoint", so it is honoured here rather than
            // guessed at from the method's shape.
            .Where(method => !method.GetCustomAttributes<NonActionAttribute>().Any());

    /// <summary>
    /// Whether a method was written on a controller in this application rather than inherited from
    /// the framework. It is what lets the scan include inherited actions without also including
    /// every public member of <see cref="ControllerBase"/>.
    /// </summary>
    private static bool IsDeclaredOnAnApiController(MethodInfo method) =>
        IsDeclaredOnAControllerIn(method, ApiAssembly);

    /// <summary>
    /// The rule itself, with the assembly as a parameter so the fixture test below can exercise it
    /// over a controller hierarchy of its own rather than having to add one to the API.
    /// </summary>
    private static bool IsDeclaredOnAControllerIn(MethodInfo method, Assembly assembly) =>
        method.DeclaringType is { } declaring
        && declaring.Assembly == assembly
        && typeof(ControllerBase).IsAssignableFrom(declaring);

    private static bool IsAllowlisted(ApiEndpoint endpoint) =>
        MembershipNotRequiredAllowlist.Contains(
            new MembershipNotRequiredEndpoint(endpoint.Route, endpoint.HttpMethod));

    /// <summary>
    /// The guard under <see cref="Endpoints"/>: no public action is left out of the classification
    /// because it has no HTTP method attribute. Such a method is unreachable under
    /// <c>[ApiController]</c>'s attribute routing, so finding one means either a dead public method
    /// or a routing convention this test does not model - and the second would be an endpoint
    /// nobody classified.
    /// </summary>
    [Fact]
    public void No_public_controller_method_is_routed_without_an_http_method_attribute()
    {
        var unrouted = Controllers()
            .SelectMany(type => ActionCandidatesOf(type)
                .Where(method => !method.GetCustomAttributes<HttpMethodAttribute>().Any())
                .Select(method => $"{type.Name}.{method.Name}"))
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal)
            .ToArray();

        Assert.True(
            unrouted.Length == 0,
            "A public method on a controller must declare its HTTP method, so the "
                + "endpoint-classification rule above sees it. Offending method(s): "
                + $"{string.Join(", ", unrouted)}.");
    }

    private static ApiEndpoint Endpoint(string route, string httpMethod) =>
        Assert.Single(EndpointsAt(route, httpMethod));

    /// <summary>
    /// Every action routed at one route and verb. Usually one, but a route that offers a JSON and a
    /// multipart overload has two, and each of them is separately reachable and separately
    /// authorized.
    /// </summary>
    private static List<ApiEndpoint> EndpointsAt(string route, string httpMethod) =>
        [.. Endpoints().Where(endpoint =>
            string.Equals(endpoint.Route, route, StringComparison.Ordinal)
            && string.Equals(endpoint.HttpMethod, httpMethod, StringComparison.Ordinal))];

    /// <summary>
    /// The endpoint's route as a reviewer reads it in the controller: the controller's own
    /// <c>[Route]</c> template with the <c>[controller]</c> token expanded, joined to the HTTP
    /// method attribute's template.
    /// </summary>
    private static string RouteOf(Type controller, HttpMethodAttribute http)
    {
        var controllerTemplate = (controller.GetCustomAttribute<RouteAttribute>()?.Template ?? string.Empty)
            .Replace(
                "[controller]",
                controller.Name.EndsWith("Controller", StringComparison.Ordinal)
                    ? controller.Name[..^"Controller".Length]
                    : controller.Name,
                StringComparison.Ordinal);

        return string.Join('/', new[] { controllerTemplate, http.Template }
            .Where(segment => !string.IsNullOrEmpty(segment))
            .Select(segment => segment!.Trim('/')));
    }

    /// <summary>
    /// Which of the six classes an endpoint is in. A set rather than a single value, so
    /// <see cref="No_endpoint_is_in_more_than_one_class"/> can assert the exclusivity instead of
    /// this helper hiding it behind a first match.
    /// </summary>
    private static List<EndpointClass> ClassesOf(ApiEndpoint endpoint)
    {
        List<EndpointClass> classes = [];

        if (CapabilitiesOf(endpoint).Count > 0)
        {
            classes.Add(EndpointClass.CapabilityPolicy);
        }

        if (HasPlatformDiagnosticsMarker(endpoint) && HasPlatformAdminPolicy(endpoint))
        {
            classes.Add(EndpointClass.PlatformDiagnostics);
        }

        // Matched on route and method, not route alone (issue #681): an exemption belongs to one
        // endpoint, and a second action at the same route is a second endpoint.
        if (HasMembershipNotRequiredMarker(endpoint) && IsAllowlisted(endpoint))
        {
            classes.Add(EndpointClass.MembershipNotRequired);
        }

        if (string.Equals(endpoint.Route, OwnAccessRoute, StringComparison.Ordinal)
            && string.Equals(endpoint.HttpMethod, OwnAccessMethod, StringComparison.Ordinal))
        {
            classes.Add(EndpointClass.OwnAccess);
        }

        // Both halves and the reviewed route, matched on route and method like class 3: the marker
        // alone grants nothing, the policy alone is not a membership bypass, and an endpoint not on
        // the allowlist is classified on its own merits - which for this shape means not classified
        // at all, and so a build failure.
        if (HasPriceCollectorMarker(endpoint)
            && HasPriceCollectorPolicy(endpoint)
            && IsPriceCollectorAllowlisted(endpoint))
        {
            classes.Add(EndpointClass.PriceCollector);
        }

        // Both halves and the reviewed route, matched on route and method: the marker without
        // [AllowAnonymous] would be an endpoint nobody can reach, [AllowAnonymous] without the marker
        // is exactly the open endpoint this test exists to refuse, and a marked route not on the
        // allowlist is not classified at all, and so a build failure.
        if (HasPublicFeedbackMarker(endpoint)
            && HasAttribute<AllowAnonymousAttribute>(endpoint)
            && IsPublicFeedbackAllowlisted(endpoint))
        {
            classes.Add(EndpointClass.PublicFeedback);
        }

        return classes;
    }

    /// <summary>
    /// Every capability the endpoint requires: the action's own and its controller's, because
    /// authorization metadata accumulates down the endpoint and both are enforced.
    /// </summary>
    private static List<Capability> CapabilitiesOf(ApiEndpoint endpoint) =>
    [
        .. new[]
        {
            endpoint.Method.GetCustomAttribute<RequireCapabilityAttribute>(),
            endpoint.Controller.GetCustomAttribute<RequireCapabilityAttribute>(inherit: true),
        }
            .Where(attribute => attribute is not null)
            .Select(attribute => attribute!.Capability)
            .Distinct(),
    ];

    private static bool HasPlatformDiagnosticsMarker(ApiEndpoint endpoint) =>
        HasAttribute<PlatformDiagnosticsEndpointAttribute>(endpoint);

    private static bool HasMembershipNotRequiredMarker(ApiEndpoint endpoint) =>
        HasAttribute<MembershipNotRequiredEndpointAttribute>(endpoint);

    private static bool HasPriceCollectorMarker(ApiEndpoint endpoint) =>
        HasAttribute<PriceCollectorEndpointAttribute>(endpoint);

    private static bool IsPriceCollectorAllowlisted(ApiEndpoint endpoint) =>
        PriceCollectorAllowlist.Contains(
            new PriceCollectorEndpoint(endpoint.Route, endpoint.HttpMethod));

    private static bool HasPublicFeedbackMarker(ApiEndpoint endpoint) =>
        HasAttribute<PublicFeedbackEndpointAttribute>(endpoint);

    private static bool IsPublicFeedbackAllowlisted(ApiEndpoint endpoint) =>
        PublicFeedbackAllowlist.Contains(
            new PublicFeedbackEndpoint(endpoint.Route, endpoint.HttpMethod));

    private static bool HasPriceCollectorPolicy(ApiEndpoint endpoint) =>
        AuthorizeAttributesOf(endpoint)
            .Any(authorize => string.Equals(authorize.Policy, PriceCollectorPolicy.Name, StringComparison.Ordinal));

    private static bool HasPlatformAdminPolicy(ApiEndpoint endpoint) =>
        AuthorizeAttributesOf(endpoint)
            .Any(authorize => string.Equals(authorize.Policy, PlatformAdminPolicy.Name, StringComparison.Ordinal));

    /// <summary>
    /// Every <c>[Authorize]</c> on the action and on its controller, because authorization metadata
    /// accumulates down the endpoint and all of it is enforced.
    /// </summary>
    private static IEnumerable<AuthorizeAttribute> AuthorizeAttributesOf(ApiEndpoint endpoint) =>
        endpoint.Method.GetCustomAttributes<AuthorizeAttribute>()
            .Concat(endpoint.Controller.GetCustomAttributes<AuthorizeAttribute>(inherit: true));

    /// <summary>
    /// Whether the action or its controller carries <typeparamref name="TAttribute"/>. Asked over
    /// the attribute <em>collection</em> rather than a single attribute, because
    /// <see cref="RequireCapabilityAttribute"/> is itself an <see cref="AuthorizeAttribute"/>: a
    /// controller with both <c>[Authorize]</c> and <c>[RequireCapability]</c> carries two of them,
    /// which the single-attribute lookup refuses to answer at all.
    /// </summary>
    private static bool HasAttribute<TAttribute>(ApiEndpoint endpoint)
        where TAttribute : Attribute =>
        endpoint.Method.GetCustomAttributes<TAttribute>().Any()
        || endpoint.Controller.GetCustomAttributes<TAttribute>(inherit: true).Any();

    #endregion
}
