namespace Inventory.Application.Feedback.Retention;

/// <summary>
/// One service scope whose current business is a business the reply-email erasure is running for
/// (issue #1434), and the only thing the runner may do inside it.
///
/// <para>Disposing it ends that scope, and with it the <c>AppDbContext</c> everything in it read and
/// wrote - exactly as the end of a request does. One business is one scope, so the erasure of
/// business A can never reuse the context or the change tracker of business B.</para>
/// </summary>
public interface IFeedbackRetentionBusinessScope : IAsyncDisposable
{
    /// <summary>
    /// Runs <see cref="EraseResolvedFeedbackReplyEmails"/> for this business inside that scope.
    /// </summary>
    Task<FeedbackReplyEmailErasure> EraseAsync(CancellationToken cancellationToken);
}

/// <summary>
/// The two service scopes the daily reply-email erasure needs, behind one port so its loop stays free
/// of the hosting container (issue #1434). It is deliberately
/// <c>INayaxSalesReconciliationScopes</c>'s shape (issue #1104), for the same reasons.
///
/// <para><strong>They are two scopes and not one, and the difference is the tenancy story.</strong>
/// Deciding <em>which</em> businesses to sweep happens in a scope that has resolved <em>no</em>
/// business, where nothing tenant-owned is readable at all - which is why the one table that read
/// touches is the structurally non-tenant-owned <c>Businesses</c>, and why this erasure needs no
/// reviewed <c>IgnoreQueryFilters</c> path. Everything a business's erasure then does happens in a
/// scope resolved to that one business, where the ordinary filters and
/// <c>BusinessOwnershipEnforcer</c> are fully in force. Neither scope outlives what it was opened
/// for.</para>
///
/// <para><strong>The business ids come from that enumeration and from nowhere else.</strong> There is
/// no configuration, no argument and no message that chooses one, which is the same shape
/// <c>ConnectedMachineSnapshotCommand</c>'s per-business recorder has.</para>
/// </summary>
public interface IFeedbackRetentionScopes
{
    /// <summary>
    /// Opens a scope that has resolved no business, asks which businesses there are, and closes it
    /// again.
    /// </summary>
    Task<IReadOnlyList<int>> ListBusinessIdsAsync(CancellationToken cancellationToken);

    /// <summary>Opens a scope resolved to <paramref name="businessId"/>.</summary>
    IFeedbackRetentionBusinessScope CreateForBusiness(int businessId);
}
