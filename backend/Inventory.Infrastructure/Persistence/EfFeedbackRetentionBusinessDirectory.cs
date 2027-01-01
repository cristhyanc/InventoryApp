using Inventory.Application.Feedback.Retention;
using Inventory.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace Inventory.Infrastructure.Persistence;

/// <summary>
/// The EF adapter of <see cref="IFeedbackRetentionBusinessDirectory"/> (issue #1434): one statement
/// over <c>Businesses</c>, projecting that table's own keys.
///
/// <para><strong>There is no <c>IgnoreQueryFilters</c> here, and there does not need to be.</strong>
/// <c>Businesses</c> is one of the structurally non-tenant-owned tables (AGENTS.md § Tenant ownership
/// and data isolation), so it carries no tenant query filter at all: a context that has resolved no
/// business reads it while reaching not one tenant-owned row - which is exactly what
/// <c>ConnectedMachineSnapshotJob</c> relies on for the same question, and is the reason this issue
/// adds none of the reviewed filter-ignoring paths.</para>
///
/// <para>It is read-only, makes no raw SQL statement, takes no unscoped context and takes no argument
/// but the cancellation token, so there is no predicate, column list, page, sort or status a caller
/// could widen it with. What leaves it is a list of keys and nothing else: no name, no status, no
/// instant, no contact detail and nothing any business trades.</para>
/// </summary>
public sealed class EfFeedbackRetentionBusinessDirectory : IFeedbackRetentionBusinessDirectory
{
    private readonly AppDbContext _db;

    public EfFeedbackRetentionBusinessDirectory(AppDbContext db)
    {
        _db = db;
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<int>> ListBusinessIdsAsync(CancellationToken cancellationToken) =>
        await _db.Businesses
            .AsNoTracking()
            .OrderBy(business => business.Id)
            .Select(business => business.Id)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
}
