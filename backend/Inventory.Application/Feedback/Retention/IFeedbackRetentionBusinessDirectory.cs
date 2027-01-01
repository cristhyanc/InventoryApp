namespace Inventory.Application.Feedback.Retention;

/// <summary>
/// Which businesses the daily reply-email erasure runs for (issue #1434): every business this
/// application holds, in key order.
///
/// <para><strong>It reads no tenant-owned row and ignores no query filter.</strong> <c>Businesses</c>
/// is one of the structurally non-tenant-owned tables (AGENTS.md § Tenant ownership and data
/// isolation), so a scope that has resolved no business reads it through the ordinary model with no
/// <c>IgnoreQueryFilters</c> statement anywhere - exactly as <c>ConnectedMachineSnapshotJob</c>
/// enumerates the businesses it counts for. That is deliberate and is what keeps this issue from
/// needing a reviewed filter-ignoring path of its own.</para>
///
/// <para><strong>Every business, not only the active ones.</strong> The promise the Privacy Policy
/// makes is to the person who sent the feedback, and it does not depend on the lifecycle of the
/// business that received it: a deactivated business still holds the row, so its customers' addresses
/// still come due. The erasure writes nothing a business's status guards - no membership, no
/// credential and no trading record - so there is nothing here for
/// <c>ActiveBusinessWritePolicy</c> to be about.</para>
///
/// <para>One method taking nothing but the cancellation token: no predicate, no column list, no page,
/// no sort and no status to ask for, so there is nothing a caller could widen it with, and what it
/// answers is a list of keys rather than anything about a business.</para>
/// </summary>
public interface IFeedbackRetentionBusinessDirectory
{
    /// <summary>
    /// Every business's key, in ascending key order so a sweep, a rerun and a test all see them the
    /// same way.
    /// </summary>
    Task<IReadOnlyList<int>> ListBusinessIdsAsync(CancellationToken cancellationToken);
}
