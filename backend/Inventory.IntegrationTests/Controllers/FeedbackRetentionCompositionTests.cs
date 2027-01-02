using Inventory.Application.Feedback.Retention;
using Inventory.Application.Tenancy;
using Inventory.Application.Time;
using Inventory.Domain.Feedback;
using Inventory.Domain.Machines;
using Inventory.Domain.Tenancy;
using Inventory.Infrastructure.Data;
using Inventory.Infrastructure.Feedback;
using Inventory.Infrastructure.Models;
using Inventory.Infrastructure.Persistence;
using InventoryApi.Adapters.FeedbackRetention;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace InventoryApi.Tests.Controllers;

/// <summary>
/// Decision D6's reply-email erasure over the composed host (issue #1434): where its work gets its
/// business from, that everything it needs really is registered, and that one real sweep erases each
/// business's due addresses inside that business's own scope and nothing else.
///
/// <para>It is not a request, so nothing resolves an actor. The business enumeration runs in a scope
/// that has resolved <em>no</em> business - and reaches no tenant-owned row there, which is why it
/// needs no <c>IgnoreQueryFilters</c> statement - and each business's erasure happens in a scope
/// resolved to that one business, where the ordinary tenant filters and
/// <c>BusinessOwnershipEnforcer</c> are fully in force. That is the same arrangement
/// <see cref="NayaxSalesReconciliationCompositionTests"/> asserts for the hourly reconciliation.</para>
///
/// <para>Resolving the use case here is the composition check a background worker would otherwise only
/// get in production: a missing registration would be found a day after a deployment, in a log, rather
/// than in this file.</para>
/// </summary>
public sealed class FeedbackRetentionCompositionTests
    : IClassFixture<FeedbackRetentionCompositionTests.ApiFactory>
{
    private const int BusinessA = 1;
    private const int BusinessB = 2;

    private const string AddressA = "first.customer@example.com";
    private const string AddressB = "second.customer@example.com";

    private static readonly DateTime Received = new(2026, 12, 17, 1, 0, 0, DateTimeKind.Utc);

    private readonly ApiFactory _factory;

    public FeedbackRetentionCompositionTests(ApiFactory factory)
    {
        _factory = factory;
    }

    /// <summary>
    /// The runner, its schedule and its log sink are one per process, because the schedule is a fact
    /// about this process rather than about one business.
    /// </summary>
    [Fact]
    public void The_runner_and_its_ports_are_one_per_process()
    {
        using var first = _factory.Services.CreateScope();
        using var second = _factory.Services.CreateScope();

        Assert.Same(
            first.ServiceProvider.GetRequiredService<FeedbackReplyEmailRetentionRunner>(),
            second.ServiceProvider.GetRequiredService<FeedbackReplyEmailRetentionRunner>());

        Assert.IsType<SystemFeedbackRetentionSchedule>(
            _factory.Services.GetRequiredService<IFeedbackRetentionSchedule>());
        Assert.IsType<LoggingFeedbackRetentionLog>(
            _factory.Services.GetRequiredService<IFeedbackRetentionLog>());
        Assert.IsType<ServiceScopeFeedbackRetentionScopes>(
            _factory.Services.GetRequiredService<IFeedbackRetentionScopes>());
    }

    /// <summary>
    /// The enumeration happens in a scope that has resolved <strong>no business</strong>, and reaches
    /// no tenant-owned row there - which is precisely why this change needed no reviewed
    /// <c>IgnoreQueryFilters</c> path: the one table it reads carries no tenant filter.
    /// </summary>
    [Fact]
    public void The_scope_the_business_enumeration_runs_in_has_resolved_no_business()
    {
        using var scope = _factory.Services.CreateScope();

        var businessScope = scope.ServiceProvider.GetRequiredService<IBusinessScope>();
        Assert.Equal(BusinessScopeState.Denied, businessScope.State);
        Assert.Null(businessScope.BusinessId);

        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        Assert.True(db.TenantFilteringEnabled);
        Assert.Null(db.CurrentBusinessId);
        Assert.Empty(db.CustomerFeedback.ToList());

        Assert.IsType<EfFeedbackRetentionBusinessDirectory>(
            scope.ServiceProvider.GetRequiredService<IFeedbackRetentionBusinessDirectory>());
    }

    /// <summary>
    /// A business's run scope publishes exactly one business, once, and the use case resolved in it is
    /// the real one with the real adapter behind it.
    /// </summary>
    [Fact]
    public async Task A_business_run_scope_resolves_one_business_once_and_composes_the_use_case()
    {
        var scopes = _factory.Services.GetRequiredService<IFeedbackRetentionScopes>();

        await using var work = scopes.CreateForBusiness(BusinessA);
        Assert.NotNull(work);

        using var scope = _factory.Services.CreateScope();
        scope.ServiceProvider.GetRequiredService<BusinessScope>().ResolveForHostedWork(BusinessId.From(BusinessA));

        Assert.NotNull(scope.ServiceProvider.GetRequiredService<EraseResolvedFeedbackReplyEmails>());
        Assert.IsType<EfFeedbackReplyEmailRetentionStore>(
            scope.ServiceProvider.GetRequiredService<IFeedbackReplyEmailRetentionStore>());

        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        Assert.True(db.TenantFilteringEnabled);
        Assert.Equal(BusinessA, db.CurrentBusinessId);
    }

    /// <summary>
    /// One real sweep over two businesses: each erases its own due address, neither touches the
    /// other's, and the item that is not yet due keeps its address. A second sweep immediately
    /// afterwards erases nothing at all, which is the idempotence the issue asks for.
    /// </summary>
    [Fact]
    public async Task One_sweep_erases_each_businesss_due_address_and_a_second_sweep_erases_nothing()
    {
        var seeded = await _factory.SeedAsync();
        var runner = _factory.Services.GetRequiredService<FeedbackReplyEmailRetentionRunner>();

        var sweep = await runner.SweepOnceAsync(CancellationToken.None);

        Assert.Equal(2, sweep.Businesses);
        Assert.Equal(2, sweep.Erased);
        Assert.Equal(0, sweep.Failed);
        Assert.Null(sweep.ListFailure);

        Assert.Null(await _factory.ReplyEmailAsync(seeded.DueInA));
        Assert.Null(await _factory.ReplyEmailAsync(seeded.DueInB));
        Assert.Equal(AddressA, await _factory.ReplyEmailAsync(seeded.NotYetDueInA));

        var again = await runner.SweepOnceAsync(CancellationToken.None);
        Assert.Equal(0, again.Erased);
        Assert.Equal(AddressA, await _factory.ReplyEmailAsync(seeded.NotYetDueInA));
    }

    /// <summary>
    /// No registration anywhere hands this sweep an unscoped context: the opt-out of
    /// <c>UnscopedBusinessScope</c> stays unresolvable, exactly as
    /// <see cref="BusinessScopeCompositionTests"/> asserts for every request path.
    /// </summary>
    [Fact]
    public void No_registration_gives_the_erasure_unrestricted_access()
    {
        using var scope = _factory.Services.CreateScope();

        Assert.Null(scope.ServiceProvider.GetService<UnscopedBusinessScope>());
        Assert.IsNotType<UnscopedBusinessScope>(scope.ServiceProvider.GetRequiredService<IBusinessScope>());
    }

    /// <summary>
    /// The worker is hosting glue and nothing else: its only dependency is the Application-layer
    /// runner, so no rule, no scope and no context can live in it.
    /// </summary>
    [Fact]
    public void The_worker_depends_on_nothing_but_the_application_runner()
    {
        Assert.Equal(
            [typeof(FeedbackReplyEmailRetentionRunner)],
            typeof(FeedbackReplyEmailRetentionWorker)
                .GetConstructors()
                .SelectMany(constructor => constructor.GetParameters())
                .Select(parameter => parameter.ParameterType));
    }

    /// <summary>The feedback ids one seeding left behind.</summary>
    public sealed record SeededFeedback(long DueInA, long NotYetDueInA, long DueInB);

    public sealed class ApiFactory : WebApplicationFactory<Program>
    {
        private readonly SqliteConnection _connection = new("Data Source=:memory:");

        /// <summary>
        /// Seeds two businesses, a machine and link each, one due item each and one that is not yet
        /// due. Everything older is cleared first, so the class's tests do not depend on each other's
        /// order.
        /// </summary>
        public async Task<SeededFeedback> SeedAsync()
        {
            // The host's own clock, because the erasure counts from it: the seeded instants have to be
            // relative to the same "now" the use case will read.
            var now = Services.GetRequiredService<IClock>().UtcNow;

            var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_connection).Options;

            await using var setup = TestAppDbContext.Unrestricted(options);
            await setup.Database.EnsureCreatedAsync();

            setup.CustomerFeedback.RemoveRange(await setup.CustomerFeedback.ToListAsync());
            await setup.SaveChangesAsync();

            foreach (var businessId in new[] { BusinessA, BusinessB })
            {
                if (!await setup.Businesses.AnyAsync(business => business.Id == businessId))
                {
                    setup.Businesses.Add(new Business
                    {
                        Id = businessId,
                        Name = $"Vending {businessId}",
                        Status = BusinessStatus.Active,
                        CreatedAtUtc = Received,
                    });
                }
            }

            await setup.SaveChangesAsync();

            var (machineA, linkA) = await EnsureMachineAsync(setup, BusinessA);
            var (machineB, linkB) = await EnsureMachineAsync(setup, BusinessB);

            var dueInA = Feedback(BusinessA, machineA, linkA, AddressA, now - TimeSpan.FromDays(120));
            var notYetDueInA = Feedback(BusinessA, machineA, linkA, AddressA, now - TimeSpan.FromDays(30));
            var dueInB = Feedback(BusinessB, machineB, linkB, AddressB, now - TimeSpan.FromDays(400));
            setup.CustomerFeedback.AddRange(dueInA, notYetDueInA, dueInB);
            await setup.SaveChangesAsync();

            return new SeededFeedback(dueInA.Id, notYetDueInA.Id, dueInB.Id);
        }

        public async Task<string?> ReplyEmailAsync(long feedbackId)
        {
            var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_connection).Options;
            await using var reader = TestAppDbContext.Unrestricted(options);
            return (await reader.CustomerFeedback.AsNoTracking().SingleAsync(item => item.Id == feedbackId))
                .ReplyEmail;
        }

        private static async Task<(long MachineId, int LinkId)> EnsureMachineAsync(
            AppDbContext db, int businessId)
        {
            var existing = await db.MachineFeedbackLinks
                .AsNoTracking()
                .FirstOrDefaultAsync(link => link.BusinessId == businessId);
            if (existing is not null) return (existing.MachineId, existing.Id);

            var machine = new LocalMachine { BusinessId = businessId, Name = "Lobby", IsActive = true };
            db.Machines.Add(machine);
            await db.SaveChangesAsync();

            var token = MachineFeedbackLinkPolicy.NewToken();
            var link = new MachineFeedbackLink
            {
                BusinessId = businessId,
                MachineId = machine.Id,
                Token = token,
                TokenHash = MachineFeedbackLinkPolicy.HashToken(token),
                PublicLabel = "Lobby",
                IsEnabled = true,
                Revision = 1,
                CreatedAtUtc = Received,
                ChangedAtUtc = Received,
                ChangedByDirectoryTenantId = "11111111-1111-1111-1111-111111111111",
                ChangedByObjectId = "22222222-2222-2222-2222-222222222222",
            };
            db.MachineFeedbackLinks.Add(link);
            await db.SaveChangesAsync();
            return (machine.Id, link.Id);
        }

        private static CustomerFeedbackItem Feedback(
            int businessId, long machineId, int linkId, string address, DateTime resolvedAtUtc) => new()
            {
                BusinessId = businessId,
                MachineId = machineId,
                LinkId = linkId,
                ClientRequestId = Guid.NewGuid(),
                Category = CustomerFeedbackCategory.General,
                Message = "Nice machine",
                ReplyEmail = address,
                ReceivedAtUtc = Received,
                Status = CustomerFeedbackStatus.Resolved,
                ResolvedAtUtc = resolvedAtUtc,
                StatusChangedAtUtc = resolvedAtUtc,
                Revision = 1,
            };

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            _connection.Open();

            builder.ConfigureServices(services =>
            {
                var dbContextOptions = services.SingleOrDefault(
                    descriptor => descriptor.ServiceType == typeof(DbContextOptions<AppDbContext>));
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
    }
}
