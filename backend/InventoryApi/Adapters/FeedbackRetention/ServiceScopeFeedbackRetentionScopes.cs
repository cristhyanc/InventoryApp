using Inventory.Application.Feedback.Retention;
using Inventory.Application.Tenancy;
using Inventory.Domain.Tenancy;

namespace InventoryApi.Adapters.FeedbackRetention;

/// <summary>
/// <see cref="IFeedbackRetentionScopes"/> over the host's own service scopes (issue #1434): the one
/// place the daily reply-email erasure's two scopes are opened, and the one place a business becomes
/// the current business for an erasure. It is
/// <c>Adapters/NayaxReconciliation/ServiceScopeNayaxSalesReconciliationScopes</c>'s shape exactly
/// (issue #1104).
///
/// <para><strong>It is hosting glue and holds no rule.</strong> It opens a scope, publishes a business
/// into it or deliberately does not, resolves a port or a use case and disposes the scope. Nothing
/// here decides which businesses there are, what is due, or what erasing means.</para>
///
/// <para><strong>The enumeration scope publishes no business, on purpose.</strong> A fresh
/// <c>BusinessScope</c> starts denied, so that scope reads nothing tenant-owned at all - which is
/// exactly the state <see cref="IFeedbackRetentionBusinessDirectory"/> is written for: the one table
/// it reads, <c>Businesses</c>, is structurally non-tenant-owned and carries no query filter, so the
/// enumeration needs no <c>IgnoreQueryFilters</c> statement and this issue adds none.</para>
///
/// <para><strong>The work scope publishes exactly one business, once.</strong>
/// <see cref="IFeedbackRetentionBusinessScope"/> resolves that scope's <c>BusinessScope</c> to the
/// business id the enumeration answered with - never to anything configured or passed in - and
/// <c>BusinessScope</c> itself refuses a second resolution, so nothing later in the erasure can
/// repoint it. From that point the context, the tenant query filters and the ownership stamp are all
/// the ones a member of that business would get, which is what makes the erasure an ordinary
/// tenant-owned write.</para>
///
/// <para><strong>It is resolved as hosted work.</strong> The sweep has no request and no signed-in
/// user, so there is no membership for <c>CurrentBusinessProvider</c> to resolve the business from.
/// The scope is therefore published with <c>BusinessScope.ResolveForHostedWork</c>, which is the same
/// <c>Resolved</c> scope for every read and write and only additionally lets
/// <c>RequireBusinessIdAsync</c> answer this business - the lesson issue #1104's first production
/// sweeps taught, where the request path's <c>Resolve</c> ended every run on
/// <c>BusinessAccessDeniedException</c>.</para>
/// </summary>
public sealed class ServiceScopeFeedbackRetentionScopes : IFeedbackRetentionScopes
{
    private readonly IServiceScopeFactory _scopeFactory;

    public ServiceScopeFeedbackRetentionScopes(IServiceScopeFactory scopeFactory)
    {
        _scopeFactory = scopeFactory;
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<int>> ListBusinessIdsAsync(CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();

        // No Resolve call: this scope's BusinessScope stays denied, because which businesses there are
        // is what the read is for rather than something it already knows - and because nothing
        // tenant-owned may be reachable while it asks.
        return await scope.ServiceProvider
            .GetRequiredService<IFeedbackRetentionBusinessDirectory>()
            .ListBusinessIdsAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    /// <inheritdoc />
    public IFeedbackRetentionBusinessScope CreateForBusiness(int businessId)
    {
        var scope = _scopeFactory.CreateAsyncScope();

        try
        {
            scope.ServiceProvider
                .GetRequiredService<BusinessScope>()
                .ResolveForHostedWork(BusinessId.From(businessId));

            return new WorkScope(scope);
        }
        catch
        {
            // A scope that could not be made current must not be left open: the business id came from
            // a stored row, so this is unreachable, and leaking a context would be the worse failure.
            scope.Dispose();
            throw;
        }
    }

    /// <summary>
    /// One business's scope, which owns both the service scope and the one use case invoked in it.
    /// </summary>
    private sealed class WorkScope : IFeedbackRetentionBusinessScope
    {
        private readonly AsyncServiceScope _scope;

        public WorkScope(AsyncServiceScope scope)
        {
            _scope = scope;
        }

        public Task<FeedbackReplyEmailErasure> EraseAsync(CancellationToken cancellationToken) =>
            _scope.ServiceProvider
                .GetRequiredService<EraseResolvedFeedbackReplyEmails>()
                .Handle(cancellationToken);

        public ValueTask DisposeAsync() => _scope.DisposeAsync();
    }
}
