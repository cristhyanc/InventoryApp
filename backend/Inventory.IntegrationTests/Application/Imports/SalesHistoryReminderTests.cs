using System.Text;
using Inventory.Application.Costing;
using Inventory.Application.Imports;
using Inventory.Application.SupportSessions;
using Inventory.Domain.Nayax;
using Inventory.Domain.Tenancy;
using Inventory.Infrastructure.Data;
using Inventory.Infrastructure.Imports;
using Inventory.Infrastructure.Persistence;
using InventoryApi.Tests.Application.Nayax;
using InventoryApi.Tests.Application.Subscriptions;
using InventoryApi.Tests.Application.Tenancy;
using InventoryApi.Tests.Application.Time;
using Xunit;

namespace InventoryApi.Tests.Application.Imports;

/// <summary>
/// The Dashboard's "Import your Nayax sales history" reminder (issue #1354), over relational SQLite:
/// when each sales file import records the business's first-import fact, that both facts are
/// set-once in the database, who may dismiss the reminder, when the server says it is eligible, and
/// that one business's facts never reach another's.
///
/// <para>It reuses the sales history import's own fixture, because that is two synthetic businesses
/// with a costed, linked catalogue and an inventory-cost baseline before every sale - so the
/// uploaded import's cost replay really runs - and an on-disk mode for the cases that need two
/// writers at once.</para>
/// </summary>
public sealed class SalesHistoryReminderTests
{
    private static readonly DateTime ImportedAt = new(2026, 11, 20, 1, 0, 0, DateTimeKind.Utc);

    private static readonly ActorIdentity Owner = Identity("aaaaaaaa-0000-0000-0000-000000000001");

    private static readonly ActorIdentity Manager = Identity("aaaaaaaa-0000-0000-0000-000000000002");

    // ---- The uploaded import ---------------------------------------------------------------------

    /// <summary>
    /// The acceptance criterion's success path: rows imported, the cost replay finished and its
    /// costs saved - and only then is the fact recorded, with the injected clock's instant and the
    /// request's member.
    /// </summary>
    [Fact]
    public async Task A_successful_upload_records_the_first_import_after_its_costs_are_saved()
    {
        await using var fixture = await NayaxSalesHistoryImportFixture.CreateAsync();
        var rebuild = new ObservedRebuild();

        await using (var db = fixture.Context())
        {
            var result = await Upload(db, Owner, rebuild).Handle(File(NayaxSalesHistoryImportFixture.Csv(4)));

            Assert.Equal(4, result.Imported);
        }

        Assert.True(rebuild.Replayed > 0);
        Assert.True(rebuild.FactWasEmptyWhenReplaying);

        var facts = await FactsAsync(fixture);
        Assert.Equal(ImportedAt, facts.FirstSalesImportAtUtc);
        Assert.Equal(Owner, facts.FirstSalesImportBy);
        Assert.Null(facts.DismissedAtUtc);
    }

    /// <summary>
    /// The rebuild-failure path the issue names explicitly: the sales are saved, the replay throws
    /// <see cref="InventoryCostDataQualityException"/>, and the fact stays empty so the reminder is
    /// still shown.
    /// </summary>
    [Fact]
    public async Task A_cost_rebuild_failure_after_the_sales_were_saved_records_nothing()
    {
        await using var fixture = await NayaxSalesHistoryImportFixture.CreateAsync();

        await using (var db = fixture.Context())
        {
            await Assert.ThrowsAsync<InventoryCostDataQualityException>(
                () => Upload(db, Owner, new FailingRebuild())
                    .Handle(File(NayaxSalesHistoryImportFixture.Csv(3))));
        }

        // The sales themselves were committed before the replay, exactly as the import documents.
        Assert.Equal(3, (await fixture.SalesAsync()).Count);
        Assert.Equal(SalesHistoryReminderFacts.None, await FactsAsync(fixture));
    }

    /// <summary>
    /// The other ways an upload does not succeed: a refused format, a file with no data row, and a
    /// file every row of which is skipped. None of them records the fact.
    /// </summary>
    [Theory]
    [InlineData("refused-format")]
    [InlineData("no-rows")]
    [InlineData("all-skipped")]
    public async Task An_upload_that_imports_nothing_records_nothing(string scenario)
    {
        await using var fixture = await NayaxSalesHistoryImportFixture.CreateAsync();

        await using (var db = fixture.Context())
        {
            var upload = Upload(db, Owner);
            switch (scenario)
            {
                case "refused-format":
                    await Assert.ThrowsAsync<InvalidOperationException>(
                        () => upload.Handle(new NayaxSalesFileInput("sales.txt", () => new MemoryStream())));
                    break;
                case "no-rows":
                    Assert.Equal(
                        new NayaxSalesImportResult(0, 0, 0),
                        await upload.Handle(File(NayaxSalesHistoryImportFixture.HeaderOnly())));
                    break;
                default:
                    var result = await upload.Handle(File(EverySkipped(3)));
                    Assert.Equal(new NayaxSalesImportResult(0, 0, 3), result);
                    break;
            }
        }

        Assert.Equal(SalesHistoryReminderFacts.None, await FactsAsync(fixture));
    }

    /// <summary>
    /// Set-once through the import itself: a later successful upload, by another member and at
    /// another instant, leaves the first one's member and instant exactly as they were.
    /// </summary>
    [Fact]
    public async Task A_later_upload_never_changes_the_recorded_first_import()
    {
        await using var fixture = await NayaxSalesHistoryImportFixture.CreateAsync();

        await using (var db = fixture.Context())
            await Upload(db, Owner).Handle(File(NayaxSalesHistoryImportFixture.Csv(2)));

        await using (var db = fixture.Context())
            await Upload(db, Manager, clockAt: ImportedAt.AddDays(3))
                .Handle(File(NayaxSalesHistoryImportFixture.Csv(2, firstTransactionId: 7_000_001)));

        var facts = await FactsAsync(fixture);
        Assert.Equal(ImportedAt, facts.FirstSalesImportAtUtc);
        Assert.Equal(Owner, facts.FirstSalesImportBy);
    }

    // ---- The background history import ----------------------------------------------------------

    /// <summary>
    /// A finished background job that imported rows is a fully successful import, credited to the
    /// member who submitted it - the identity the upload stored - at the instant it finished.
    /// </summary>
    [Fact]
    public async Task A_finished_history_job_records_its_submitter()
    {
        await using var fixture = await NayaxSalesHistoryImportFixture.CreateAsync();
        var jobId = await fixture.QueueJobAsync(NayaxSalesHistoryImportFixture.Csv(5));

        await using (var db = fixture.Context())
        {
            var result = await fixture.Process(db).Handle(jobId, CancellationToken.None);
            Assert.Equal(NayaxSalesHistoryImportJobRunOutcome.Finished, result.Outcome);
        }

        var facts = await FactsAsync(fixture);
        Assert.Equal(NayaxSalesHistoryImportFixture.RunAt, facts.FirstSalesImportAtUtc);
        Assert.Equal(NayaxSalesHistoryImportFixture.Actor(), facts.FirstSalesImportBy);
    }

    /// <summary>
    /// An accepted job is not a success, and neither is one requeued after a failed batch: nothing is
    /// recorded until the retry finishes it, and then the submitter is credited once.
    /// </summary>
    [Fact]
    public async Task A_queued_or_requeued_history_job_records_nothing_until_its_retry_finishes()
    {
        await using var fixture = await NayaxSalesHistoryImportFixture.CreateAsync();
        var jobId = await fixture.QueueJobAsync(NayaxSalesHistoryImportFixture.Csv(5));

        Assert.Equal(SalesHistoryReminderFacts.None, await FactsAsync(fixture));

        await using (var db = fixture.Context())
        {
            var failing = new CommitFailingSalesHistoryTransactions(
                new EfNayaxSalesImportTransactions(db), failOnBatch: 1);

            var result = await fixture.Process(db, failing).Handle(jobId, CancellationToken.None);
            Assert.Equal(NayaxSalesHistoryImportJobRunOutcome.Requeued, result.Outcome);
        }

        Assert.Equal(SalesHistoryReminderFacts.None, await FactsAsync(fixture));

        await using (var db = fixture.Context())
        {
            var result = await fixture.Process(db).Handle(jobId, CancellationToken.None);
            Assert.Equal(NayaxSalesHistoryImportJobRunOutcome.Finished, result.Outcome);
        }

        Assert.Equal(NayaxSalesHistoryImportFixture.Actor(), (await FactsAsync(fixture)).FirstSalesImportBy);
    }

    /// <summary>A job that finishes having skipped every row imported nothing, so it records nothing.</summary>
    [Fact]
    public async Task A_history_job_that_skipped_every_row_records_nothing()
    {
        await using var fixture = await NayaxSalesHistoryImportFixture.CreateAsync();
        var jobId = await fixture.QueueJobAsync(EverySkipped(4));

        await using (var db = fixture.Context())
        {
            var result = await fixture.Process(db).Handle(jobId, CancellationToken.None);
            Assert.Equal(NayaxSalesHistoryImportJobRunOutcome.Finished, result.Outcome);
            Assert.Equal(4, result.Progress.Skipped);
        }

        Assert.Equal(SalesHistoryReminderFacts.None, await FactsAsync(fixture));
    }

    // ---- Set-once under concurrency --------------------------------------------------------------

    /// <summary>
    /// Two first imports recorded at the same moment, on two connections to one on-disk database:
    /// exactly one call records, and the stored member and instant are that call's - never a mix.
    /// </summary>
    [Fact]
    public async Task Two_simultaneous_first_imports_keep_exactly_one_actor_and_instant()
    {
        await using var fixture = await NayaxSalesHistoryImportFixture.OnDiskAsync();
        await using var first = fixture.Context();
        await using var second = fixture.SecondWriter();

        var results = await Task.WhenAll(
            Task.Run(() => new EfSalesHistoryReminderStore(first)
                .RecordFirstSalesImportAsync(Owner, ImportedAt, CancellationToken.None)),
            Task.Run(() => new EfSalesHistoryReminderStore(second)
                .RecordFirstSalesImportAsync(Manager, ImportedAt.AddMinutes(1), CancellationToken.None)));

        Assert.Equal(1, results.Count(recorded => recorded));
        var facts = await FactsAsync(fixture);
        var (winner, instant) = results[0] ? (Owner, ImportedAt) : (Manager, ImportedAt.AddMinutes(1));
        Assert.Equal(winner, facts.FirstSalesImportBy);
        Assert.Equal(instant, facts.FirstSalesImportAtUtc);
    }

    /// <summary>The same for two members pressing "Don't remind me" at the same moment.</summary>
    [Fact]
    public async Task Two_simultaneous_dismissals_keep_exactly_one_actor_and_instant()
    {
        await using var fixture = await NayaxSalesHistoryImportFixture.OnDiskAsync();
        await using var first = fixture.Context();
        await using var second = fixture.SecondWriter();

        var results = await Task.WhenAll(
            Task.Run(() => new EfSalesHistoryReminderStore(first)
                .DismissAsync(Owner, ImportedAt, CancellationToken.None)),
            Task.Run(() => new EfSalesHistoryReminderStore(second)
                .DismissAsync(Manager, ImportedAt.AddMinutes(1), CancellationToken.None)));

        Assert.Equal(1, results.Count(recorded => recorded));
        var facts = await FactsAsync(fixture);
        var (winner, instant) = results[0] ? (Owner, ImportedAt) : (Manager, ImportedAt.AddMinutes(1));
        Assert.Equal(winner, facts.DismissedBy);
        Assert.Equal(instant, facts.DismissedAtUtc);
    }

    // ---- Dismissal -------------------------------------------------------------------------------

    /// <summary>
    /// A repeat dismissal succeeds and changes nothing: the first member and instant are kept.
    /// </summary>
    [Fact]
    public async Task A_repeat_dismissal_is_a_successful_no_op()
    {
        await using var fixture = await NayaxSalesHistoryImportFixture.CreateAsync();

        await using (var db = fixture.Context())
            await Dismiss(db, Owner, ImportedAt).Handle(CancellationToken.None);

        await using (var db = fixture.Context())
            await Dismiss(db, Manager, ImportedAt.AddDays(1)).Handle(CancellationToken.None);

        var facts = await FactsAsync(fixture);
        Assert.Equal(ImportedAt, facts.DismissedAtUtc);
        Assert.Equal(Owner, facts.DismissedBy);
    }

    /// <summary>A support session is read-only: the dismissal is refused and nothing is written.</summary>
    [Fact]
    public async Task A_support_session_cannot_dismiss_the_reminder()
    {
        await using var fixture = await NayaxSalesHistoryImportFixture.CreateAsync();

        await using (var db = TestAppDbContext.SupportSession(fixture.Options, NayaxSalesHistoryImportFixture.BusinessA))
        {
            await Assert.ThrowsAsync<SupportSessionReadOnlyException>(
                () => Dismiss(db, Owner, ImportedAt).Handle(CancellationToken.None));
        }

        Assert.Equal(SalesHistoryReminderFacts.None, await FactsAsync(fixture));
    }

    // ---- Tenant isolation ------------------------------------------------------------------------

    /// <summary>
    /// Business A's import and dismissal write business A's row only, and business B reads nothing
    /// of either - its own reminder is still eligible.
    /// </summary>
    [Fact]
    public async Task One_business_never_reads_or_writes_another_businesses_facts()
    {
        await using var fixture = await NayaxSalesHistoryImportFixture.CreateAsync();

        await using (var db = fixture.Context(NayaxSalesHistoryImportFixture.BusinessA))
        {
            await Upload(db, Owner).Handle(File(NayaxSalesHistoryImportFixture.Csv(2)));
            await Dismiss(db, Owner, ImportedAt).Handle(CancellationToken.None);
        }

        Assert.NotNull((await FactsAsync(fixture, NayaxSalesHistoryImportFixture.BusinessA)).FirstSalesImportAtUtc);
        Assert.Equal(
            SalesHistoryReminderFacts.None,
            await FactsAsync(fixture, NayaxSalesHistoryImportFixture.BusinessB));

        await using var businessB = fixture.Context(NayaxSalesHistoryImportFixture.BusinessB);
        Assert.Equal(SalesHistoryReminderFacts.None, await new EfSalesHistoryReminderStore(businessB).GetAsync(CancellationToken.None));
        Assert.True((await Eligibility(businessB).Handle(CancellationToken.None)).Shown);
    }

    /// <summary>An unresolved caller reads nothing and may write nothing.</summary>
    [Fact]
    public async Task An_unresolved_caller_reads_nothing_and_writes_nothing()
    {
        await using var fixture = await NayaxSalesHistoryImportFixture.CreateAsync();
        await using var denied = fixture.DeniedContext();
        var store = new EfSalesHistoryReminderStore(denied);

        Assert.Equal(SalesHistoryReminderFacts.None, await store.GetAsync(CancellationToken.None));
        await Assert.ThrowsAsync<CrossBusinessAccessException>(
            () => store.DismissAsync(Owner, ImportedAt, CancellationToken.None));
        await Assert.ThrowsAsync<CrossBusinessAccessException>(
            () => store.RecordFirstSalesImportAsync(Owner, ImportedAt, CancellationToken.None));
    }

    // ---- Server eligibility ----------------------------------------------------------------------

    /// <summary>A connected business on a plan with the sales file import, with neither fact, is reminded.</summary>
    [Fact]
    public async Task A_connected_business_with_neither_fact_is_shown_the_reminder()
    {
        await using var fixture = await NayaxSalesHistoryImportFixture.CreateAsync();
        await using var db = fixture.Context();

        var state = await Eligibility(db, plan: TestCurrentPlan.On(Inventory.Domain.Subscriptions.SubscriptionPlan.Pro))
            .Handle(CancellationToken.None);

        Assert.Equal(new SalesHistoryReminderState(true, null, null), state);
    }

    /// <summary>Each of the four conditions on its own turns the server's answer off.</summary>
    [Theory]
    [InlineData("no-connection")]
    [InlineData("plan-without-sales-file-import")]
    [InlineData("first-import-recorded")]
    [InlineData("dismissed")]
    public async Task Each_condition_on_its_own_hides_the_reminder(string scenario)
    {
        await using var fixture = await NayaxSalesHistoryImportFixture.CreateAsync();

        if (scenario == "first-import-recorded")
        {
            await using var seed = fixture.Context();
            await new EfSalesHistoryReminderStore(seed).RecordFirstSalesImportAsync(Owner, ImportedAt, CancellationToken.None);
        }
        else if (scenario == "dismissed")
        {
            await using var seed = fixture.Context();
            await Dismiss(seed, Owner, ImportedAt).Handle(CancellationToken.None);
        }

        await using var db = fixture.Context();
        var state = await Eligibility(
                db,
                connected: scenario != "no-connection",
                plan: scenario == "plan-without-sales-file-import" ? TestCurrentPlan.Free() : null)
            .Handle(CancellationToken.None);

        Assert.False(state.Shown);
        Assert.Equal(scenario == "first-import-recorded" ? (DateTime?)ImportedAt : null, state.FirstSalesImportAtUtc);
        Assert.Equal(scenario == "dismissed" ? (DateTime?)ImportedAt : null, state.DismissedAtUtc);
    }

    // ---- Helpers ---------------------------------------------------------------------------------

    private static ImportNayaxSales Upload(
        AppDbContext db, ActorIdentity actor, IRebuildProductCost? rebuild = null, DateTime? clockAt = null)
    {
        var replay = rebuild ?? TestCostingUseCases.Rebuild(db);
        if (replay is ObservedRebuild observed)
            observed.Attach(db, TestCostingUseCases.Rebuild(db));

        return new ImportNayaxSales(
            new ClosedXmlNayaxSalesWorkbookReader(),
            new EfNayaxSalesImportStore(db),
            new EfNayaxSalesImportTransactions(db),
            TestCostingUseCases.CostSale(db, TestCostingUseCases.Rebuild(db)),
            replay,
            new EfNayaxProductLinkStore(db),
            new FirstSalesImportRecorder(
                new EfSalesHistoryReminderStore(db),
                FakeAuthenticatedActorAccessor.Identified(actor),
                new FakeClock(clockAt ?? ImportedAt)));
    }

    private static DismissSalesHistoryReminder Dismiss(AppDbContext db, ActorIdentity actor, DateTime at) =>
        new(new EfSalesHistoryReminderStore(db), FakeAuthenticatedActorAccessor.Identified(actor), new FakeClock(at));

    private static GetSalesHistoryReminder Eligibility(
        AppDbContext db, bool connected = true, Inventory.Application.Subscriptions.CurrentPlan? plan = null) =>
        new(
            new EfSalesHistoryReminderStore(db),
            connected
                ? new FakeNayaxConnectionStore("operator-1", "token", NayaxConnectionStatus.Ready)
                : new FakeNayaxConnectionStore(),
            plan ?? TestCurrentPlan.Unrestricted());

    private static async Task<SalesHistoryReminderFacts> FactsAsync(
        NayaxSalesHistoryImportFixture fixture, int businessId = NayaxSalesHistoryImportFixture.BusinessA)
    {
        await using var db = fixture.Context(businessId);
        return await new EfSalesHistoryReminderStore(db).GetAsync(CancellationToken.None);
    }

    private static NayaxSalesFileInput File(string csv) =>
        new("sales.csv", () => new MemoryStream(Encoding.UTF8.GetBytes(csv)));

    /// <summary>
    /// Rows that every import skips: the fixture's own completed sales with a machine id of 0, which
    /// is not a positive machine identifier.
    /// </summary>
    private static string EverySkipped(int rows) =>
        NayaxSalesHistoryImportFixture.Csv(rows)
            .Replace($",{NayaxSalesHistoryImportFixture.MachineId},", ",0,", StringComparison.Ordinal);

    private static ActorIdentity Identity(string objectId)
    {
        ActorIdentity.TryCreate("bbbbbbbb-0000-0000-0000-000000000001", objectId, out var identity);
        return identity!;
    }

    /// <summary>
    /// The real replay, observing that the first-import fact is still empty while it runs - which is
    /// what "recorded only after the cost rebuild completes" means from the inside.
    /// </summary>
    private sealed class ObservedRebuild : IRebuildProductCost
    {
        private AppDbContext? _db;
        private IRebuildProductCost? _inner;

        public int Replayed { get; private set; }

        public bool FactWasEmptyWhenReplaying { get; private set; } = true;

        public void Attach(AppDbContext db, IRebuildProductCost inner)
        {
            _db = db;
            _inner = inner;
        }

        public async Task<InventoryCostRebuildResult> RebuildAsync(
            long productId,
            DateTime? recostCompletedSalesFrom = null,
            bool dryRun = false,
            CancellationToken cancellationToken = default)
        {
            Replayed++;
            var facts = await new EfSalesHistoryReminderStore(_db!).GetAsync(cancellationToken);
            FactWasEmptyWhenReplaying &= facts.FirstSalesImportAtUtc is null;

            return await _inner!.RebuildAsync(productId, recostCompletedSalesFrom, dryRun, cancellationToken);
        }

        public Task<InventoryCostRebuildResult> RebuildCostingOnlyAsync(
            long productId, DateTime recostCompletedSalesFrom, CancellationToken cancellationToken = default) =>
            _inner!.RebuildCostingOnlyAsync(productId, recostCompletedSalesFrom, cancellationToken);

        public Task<decimal?> GetAverageUnitCostAtAsync(
            long productId, DateTime saleTime, long? saleTransactionId = null, CancellationToken cancellationToken = default) =>
            _inner!.GetAverageUnitCostAtAsync(productId, saleTime, saleTransactionId, cancellationToken);

        public Task<decimal?> GetLatestPurchaseUnitCostBeforeAsync(
            long productId, DateTime saleTime, long? saleTransactionId = null, CancellationToken cancellationToken = default) =>
            _inner!.GetLatestPurchaseUnitCostBeforeAsync(productId, saleTime, saleTransactionId, cancellationToken);
    }

    /// <summary>A replay that finds a fatal history, as the real one does for an uncosted restock.</summary>
    private sealed class FailingRebuild : IRebuildProductCost
    {
        public Task<InventoryCostRebuildResult> RebuildAsync(
            long productId,
            DateTime? recostCompletedSalesFrom = null,
            bool dryRun = false,
            CancellationToken cancellationToken = default) =>
            throw new InventoryCostDataQualityException("Fictional fatal history.");

        public Task<InventoryCostRebuildResult> RebuildCostingOnlyAsync(
            long productId, DateTime recostCompletedSalesFrom, CancellationToken cancellationToken = default) =>
            throw new InventoryCostDataQualityException("Fictional fatal history.");

        public Task<decimal?> GetAverageUnitCostAtAsync(
            long productId, DateTime saleTime, long? saleTransactionId = null, CancellationToken cancellationToken = default) =>
            Task.FromResult<decimal?>(null);

        public Task<decimal?> GetLatestPurchaseUnitCostBeforeAsync(
            long productId, DateTime saleTime, long? saleTransactionId = null, CancellationToken cancellationToken = default) =>
            Task.FromResult<decimal?>(null);
    }
}
