using Inventory.Domain.Tenancy;
using Inventory.Infrastructure.Data;
using Inventory.Infrastructure.Models;
using Inventory.Infrastructure.Persistence;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace InventoryApi.Tests.Adapters.Persistence;

/// <summary>
/// How the daily reply-email erasure finds out whose feedback to sweep (issue #1434).
///
/// <para>The point of these tests is what the adapter is <em>not</em>: it answers from a denied scope,
/// which is where it actually runs, and it does so <strong>without ignoring a query filter</strong> -
/// because <c>Businesses</c> is structurally non-tenant-owned and carries none. That is asserted here
/// beside the answer itself, because it is the reason this change needed no new reviewed
/// filter-ignoring path: the denied scope that can read every business's key can still read not one
/// tenant-owned row.</para>
/// </summary>
public class EfFeedbackRetentionBusinessDirectoryTests
{
    private static readonly DateTime At = new(2026, 12, 17, 1, 0, 0, DateTimeKind.Utc);

    /// <summary>
    /// Every business, in key order, answered from the scope the sweep really opens - one that has
    /// resolved no business at all.
    /// </summary>
    [Fact]
    public async Task Every_business_is_answered_in_key_order_from_a_denied_scope()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        var options = await CreateSqliteAsync(connection, 3, 1, 2);

        await using var denied = TestAppDbContext.Denied(options);

        Assert.Equal(
            [1, 2, 3],
            await new EfFeedbackRetentionBusinessDirectory(denied).ListBusinessIdsAsync(CancellationToken.None));
    }

    /// <summary>
    /// A deactivated or rejected business is swept too. The promise the Privacy Policy makes is to the
    /// person who sent the feedback, and it does not depend on the lifecycle of the business that
    /// received it: a business that stopped trading still holds the rows, so its customers' addresses
    /// still come due.
    /// </summary>
    [Fact]
    public async Task A_business_that_is_not_active_is_still_swept()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options;

        await using (var setup = TestAppDbContext.Unrestricted(options))
        {
            await setup.Database.EnsureCreatedAsync();
            setup.Businesses.Add(Business(1, BusinessStatus.Active));
            setup.Businesses.Add(Business(2, BusinessStatus.Deactivated));
            setup.Businesses.Add(Business(3, BusinessStatus.Rejected));
            setup.Businesses.Add(Business(4, BusinessStatus.Pending));
            await setup.SaveChangesAsync();
        }

        await using var denied = TestAppDbContext.Denied(options);

        Assert.Equal(
            [1, 2, 3, 4],
            await new EfFeedbackRetentionBusinessDirectory(denied).ListBusinessIdsAsync(CancellationToken.None));
    }

    /// <summary>
    /// An application holding no business at all sweeps nobody, which is an empty answer rather than a
    /// failure - the state every fresh test host and a brand new deployment is in.
    /// </summary>
    [Fact]
    public async Task No_businesses_is_an_empty_answer()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        var options = await CreateSqliteAsync(connection);

        await using var denied = TestAppDbContext.Denied(options);

        Assert.Empty(
            await new EfFeedbackRetentionBusinessDirectory(denied).ListBusinessIdsAsync(CancellationToken.None));
    }

    /// <summary>
    /// The scope the enumeration runs in reaches no tenant-owned row: the feedback the sweep is about
    /// is invisible to it, which is why each business's erasure happens in its own resolved scope and
    /// not in this one.
    /// </summary>
    [Fact]
    public async Task The_scope_it_answers_from_reaches_no_tenant_owned_row()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        var options = await CreateSqliteAsync(connection, 1);

        await using var denied = TestAppDbContext.Denied(options);

        Assert.True(denied.TenantFilteringEnabled);
        Assert.Null(denied.CurrentBusinessId);
        Assert.Empty(await denied.CustomerFeedback.ToListAsync());
        Assert.Empty(await denied.Machines.ToListAsync());

        Assert.Equal(
            [1],
            await new EfFeedbackRetentionBusinessDirectory(denied).ListBusinessIdsAsync(CancellationToken.None));
    }

    private static Business Business(int id, BusinessStatus status) => new()
    {
        Id = id,
        Name = $"Vending {id}",
        Status = status,
        CreatedAtUtc = At,
    };

    private static async Task<DbContextOptions<AppDbContext>> CreateSqliteAsync(
        SqliteConnection connection, params int[] businessIds)
    {
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options;

        await using var setup = TestAppDbContext.Unrestricted(options);
        await setup.Database.EnsureCreatedAsync();
        foreach (var id in businessIds)
        {
            setup.Businesses.Add(Business(id, BusinessStatus.Active));
        }

        await setup.SaveChangesAsync();
        return options;
    }
}
