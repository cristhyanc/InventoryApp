namespace InventoryApi.Auth;

/// <summary>
/// Marks one of the two anonymous customer feedback routes (issue #1425): class 6 of the endpoint
/// authorization classes, the repository owner's decision D1 of 14 December 2026.
///
/// <para>It is honoured only together with <c>[AllowAnonymous]</c> on a route named in the closed
/// allowlist of <c>EndpointAuthorizationClassificationTests</c> - <c>POST api/public/feedback/lookup</c>
/// and <c>POST api/public/feedback/submissions</c> - and any other anonymous endpoint fails the
/// build. <c>BusinessScopeMiddleware</c> resolves no business at all for a marked endpoint, signed
/// in or not, so the request always runs with a <em>denied</em> <c>BusinessScope</c>: the business is
/// read off the feedback link the token identifies, inside the store's own transaction, and nothing
/// else of any business is reachable. Never put it on an endpoint that serves business data.</para>
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, AllowMultiple = false, Inherited = true)]
public sealed class PublicFeedbackEndpointAttribute : Attribute;
