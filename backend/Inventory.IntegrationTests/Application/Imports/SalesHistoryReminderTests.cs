using System.Text;
using Inventory.Application.Costing;
using Inventory.Application.SalesSync;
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
using Microsoft.EntityFrameworkCore;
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

    /// <summary>When the inventory-cost drain runs in the background-job cases: after the job finishes.</summary>
    private static readonly DateTime DrainedAt = new(2026, 11, 19, 4, 0, 0, DateTimeKind.Utc);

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
    /// A finished history job has committed its sales but only <em>staged</em> its cost replays, so
    /// it is not yet a fully successful import: the fact stays empty while those replays are pending.
    /// The drain that runs and saves them is what credits it - to the job's submitter, at the drain's
    /// instant.
    /// </summary>
    [Fact]
    public async Task A_finished_history_job_is_credited_only_once_the_drain_has_saved_its_costs()
    {
        await using var fixture = await NayaxSalesHistoryImportFixture.CreateAsync();
        var jobId = await fixture.QueueJobAsync(NayaxSalesHistoryImportFixture.Csv(5));

        await using (var db = fixture.Context())
        {
            var result = await fixture.Process(db).Handle(jobId, CancellationToken.None);
            Assert.Equal(NayaxSalesHistoryImportJobRunOutcome.Finished, result.Outcome);
        }

        Assert.NotEmpty(await fixture.PendingRebuildsAsync());
        Assert.Equal(SalesHistoryReminderFacts.None, await FactsAsync(fixture));

        // Reading the reminder while the replays are pending neither records it nor hides it.
        await using (var db = fixture.Context())
            Assert.True((await Eligibility(db).Handle(CancellationToken.None)).Shown);
        Assert.Equal(SalesHistoryReminderFacts.None, await FactsAsync(fixture));

        await using (var db = fixture.Context())
        {
            var drained = await DrainAsync(db, DrainedAt);
            Assert.Empty(drained.StillPendingProductIds);
        }

        Assert.Empty(await fixture.PendingRebuildsAsync());
        var facts = await FactsAsync(fixture);
        Assert.Equal(DrainedAt, facts.FirstSalesImportAtUtc);
        Assert.Equal(NayaxSalesHistoryImportFixture.Actor(), facts.FirstSalesImportBy);
    }

    /// <summary>
    /// A drain whose replay fails keeps the pending rows - the job's costs are not saved - so the job
    /// is not credited and the reminder stays. A later drain that succeeds credits it.
    /// </summary>
    [Fact]
    public async Task A_failed_cost_drain_leaves_the_fact_absent_until_a_drain_succeeds()
    {
        await using var fixture = await NayaxSalesHistoryImportFixture.CreateAsync();
        var jobId = await fixture.QueueJobAsync(NayaxSalesHistoryImportFixture.Csv(5));

        await using (var db = fixture.Context())
            await fixture.Process(db).Handle(jobId, CancellationToken.None);

        await using (var db = fixture.Context())
        {
            var drained = await DrainAsync(db, DrainedAt, new FailingRebuild());
            Assert.NotEmpty(drained.StillPendingProductIds);
        }

        Assert.NotEmpty(await fixture.PendingRebuildsAsync());
        Assert.Equal(SalesHistoryReminderFacts.None, await FactsAsync(fixture));

        await using (var db = fixture.Context())
            Assert.True((await Eligibility(db).Handle(CancellationToken.None)).Shown);

        await using (var db = fixture.Context())
            await DrainAsync(db, DrainedAt.AddHours(1));

        var facts = await FactsAsync(fixture);
        Assert.Equal(DrainedAt.AddHours(1), facts.FirstSalesImportAtUtc);
        Assert.Equal(NayaxSalesHistoryImportFixture.Actor(), facts.FirstSalesImportBy);
    }

    /// <summary>
    /// A job whose cost work is already done when it finishes - its staged replays drained by
    /// another writer while it ran - is credited by the job itself, at its own finish.
    /// </summary>
    [Fact]
    public async Task A_job_finishing_with_no_cost_work_outstanding_credits_itself()
    {
        await using var fixture = await NayaxSalesHistoryImportFixture.CreateAsync();
        var jobId = await fixture.QueueJobAsync(NayaxSalesHistoryImportFixture.Csv(5));

        await using (var db = fixture.Context())
        {
            var drainingCompletion = new DrainBeforeCompleteJobStore(
                NayaxSalesHistoryImportFixture.Jobs(db),
                async () =>
                {
                    await using var other = fixture.Context();
                    Assert.Empty((await DrainAsync(other, DrainedAt)).StillPendingProductIds);
                });

            await Process(fixture, db, drainingCompletion).Handle(jobId, CancellationToken.None);
        }

        var facts = await FactsAsync(fixture);
        Assert.Equal(NayaxSalesHistoryImportFixture.RunAt, facts.FirstSalesImportAtUtc);
        Assert.Equal(NayaxSalesHistoryImportFixture.Actor(), facts.FirstSalesImportBy);
    }

    /// <summary>
    /// The process stops after the job is recorded Completed and its costs are drained, but before
    /// anything credited it - here, the settlement itself failed. The Completed job is the durable
    /// evidence, so a new scope's read of the reminder credits it, to the stored submitter.
    /// </summary>
    [Fact]
    public async Task An_interruption_after_completion_is_recovered_by_a_new_scope()
    {
        await using var fixture = await NayaxSalesHistoryImportFixture.CreateAsync();
        var jobId = await fixture.QueueJobAsync(NayaxSalesHistoryImportFixture.Csv(5));

        await using (var db = fixture.Context())
        {
            var result = await Process(fixture, db, firstImport: new ThrowingFirstSalesImportRecorder())
                .Handle(jobId, CancellationToken.None);
            Assert.Equal(NayaxSalesHistoryImportJobRunOutcome.Finished, result.Outcome);
        }

        await MarkCostWorkDrainedAsync(fixture);
        Assert.Empty(await fixture.PendingRebuildsAsync());
        Assert.Equal(SalesHistoryReminderFacts.None, await FactsAsync(fixture));

        // A rerun of the job cannot repair it - the job is final - and does not need to.
        await using (var db = fixture.Context())
        {
            var rerun = await fixture.Process(db).Handle(jobId, CancellationToken.None);
            Assert.Equal(NayaxSalesHistoryImportJobRunOutcome.NothingToDo, rerun.Outcome);
        }

        await using (var db = fixture.Context())
        {
            var state = await Eligibility(db, clockAt: DrainedAt).Handle(CancellationToken.None);
            Assert.False(state.Shown);
            Assert.Equal(DrainedAt, state.FirstSalesImportAtUtc);
        }

        Assert.Equal(NayaxSalesHistoryImportFixture.Actor(), (await FactsAsync(fixture)).FirstSalesImportBy);
    }

    /// <summary>
    /// Once credited, every later settlement - another drain, another finished job by another member,
    /// another read - keeps the first actor and instant.
    /// </summary>
    [Fact]
    public async Task Repeated_completions_keep_the_first_actor_and_instant()
    {
        await using var fixture = await NayaxSalesHistoryImportFixture.CreateAsync();
        var first = await fixture.QueueJobAsync(NayaxSalesHistoryImportFixture.Csv(5));

        await using (var db = fixture.Context())
            await fixture.Process(db).Handle(first, CancellationToken.None);
        await using (var db = fixture.Context())
            await DrainAsync(db, DrainedAt);

        var second = await fixture.QueueJobAsync(NayaxSalesHistoryImportFixture.Csv(6));
        await SetSubmitterAsync(fixture, second, Manager);

        await using (var db = fixture.Context())
            await fixture.Process(db).Handle(second, CancellationToken.None);
        await using (var db = fixture.Context())
            await DrainAsync(db, DrainedAt.AddDays(1));
        await using (var db = fixture.Context())
        {
            Assert.False(await new EfSalesHistoryReminderStore(db)
                .SettleCompletedHistoryImportAsync(DrainedAt.AddDays(2), CancellationToken.None));
            await Eligibility(db, clockAt: DrainedAt.AddDays(3)).Handle(CancellationToken.None);
        }

        var facts = await FactsAsync(fixture);
        Assert.Equal(DrainedAt, facts.FirstSalesImportAtUtc);
        Assert.Equal(NayaxSalesHistoryImportFixture.Actor(), facts.FirstSalesImportBy);
    }

    /// <summary>
    /// A job whose completion was recorded before the first-import fact existed - simulated by the
    /// marker the migration leaves on every older job - is never credited, by a drain or a read, and
    /// neither wins attribution over nor blocks a newer job: the newer job's submitter is credited
    /// once its own costs are drained.
    /// </summary>
    [Fact]
    public async Task An_older_job_neither_is_credited_nor_blocks_a_new_one()
    {
        await using var fixture = await NayaxSalesHistoryImportFixture.CreateAsync();
        var older = await fixture.QueueJobAsync(NayaxSalesHistoryImportFixture.Csv(5));
        await SetSubmitterAsync(fixture, older, Manager);

        await using (var db = fixture.Context())
            await fixture.Process(db).Handle(older, CancellationToken.None);
        await MarkCompletedBeforeTheUpgradeAsync(fixture, older);

        await using (var db = fixture.Context())
            await DrainAsync(db, DrainedAt);
        await using (var db = fixture.Context())
            Assert.True((await Eligibility(db, clockAt: DrainedAt).Handle(CancellationToken.None)).Shown);
        Assert.Equal(SalesHistoryReminderFacts.None, await FactsAsync(fixture));

        var newer = await fixture.QueueJobAsync(NayaxSalesHistoryImportFixture.Csv(6));
        await using (var db = fixture.Context())
            await fixture.Process(db).Handle(newer, CancellationToken.None);
        await using (var db = fixture.Context())
            await DrainAsync(db, DrainedAt.AddHours(1));

        var facts = await FactsAsync(fixture);
        Assert.Equal(DrainedAt.AddHours(1), facts.FirstSalesImportAtUtc);
        Assert.Equal(NayaxSalesHistoryImportFixture.Actor(), facts.FirstSalesImportBy);
    }

    /// <summary>
    /// A settlement that cannot be written does not fail the reminder read: it answers from the
    /// stored facts, and the fact stays for the next drain, job or read to settle.
    /// </summary>
    [Fact]
    public async Task A_failed_settlement_does_not_fail_the_reminder_read()
    {
        await using var fixture = await NayaxSalesHistoryImportFixture.CreateAsync();
        await using var db = fixture.Context();

        var state = await new GetSalesHistoryReminder(
                new SettlementFailingStore(new EfSalesHistoryReminderStore(db)),
                new FakeNayaxConnectionStore("operator-1", "token", NayaxConnectionStatus.Ready),
                TestCurrentPlan.Unrestricted(),
                new FakeClock(ImportedAt))
            .Handle(CancellationToken.None);

        Assert.True(state.Shown);
        Assert.Null(state.FirstSalesImportAtUtc);
    }

    /// <summary>
    /// An accepted job is not a success, and neither is one requeued after a failed batch: nothing is
    /// recorded until the retry finishes it and its costs are drained, and then the submitter is
    /// credited once.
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

        // Nothing a drain finds can credit a job that has not finished.
        await using (var db = fixture.Context())
            await DrainAsync(db, DrainedAt);
        Assert.Equal(SalesHistoryReminderFacts.None, await FactsAsync(fixture));

        await using (var db = fixture.Context())
        {
            var result = await fixture.Process(db).Handle(jobId, CancellationToken.None);
            Assert.Equal(NayaxSalesHistoryImportJobRunOutcome.Finished, result.Outcome);
        }

        await using (var db = fixture.Context())
            await DrainAsync(db, DrainedAt.AddHours(1));

        Assert.Equal(NayaxSalesHistoryImportFixture.Actor(), (await FactsAsync(fixture)).FirstSalesImportBy);
    }

    /// <summary>A job that finishes having skipped every row imported nothing, so nothing ever credits it.</summary>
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

        await using (var db = fixture.Context())
            await DrainAsync(db, DrainedAt);

        Assert.Equal(SalesHistoryReminderFacts.None, await FactsAsync(fixture));
    }

    /// <summary>
    /// A read-only support session's read of the reminder settles nothing, even when a finished job's
    /// costs are drained: it writes nothing at all.
    /// </summary>
    [Fact]
    public async Task A_support_session_read_settles_nothing()
    {
        await using var fixture = await NayaxSalesHistoryImportFixture.CreateAsync();
        var jobId = await fixture.QueueJobAsync(NayaxSalesHistoryImportFixture.Csv(5));

        await using (var db = fixture.Context())
            await Process(fixture, db, firstImport: new ThrowingFirstSalesImportRecorder())
                .Handle(jobId, CancellationToken.None);
        await MarkCostWorkDrainedAsync(fixture);

        await using (var db = TestAppDbContext.SupportSession(fixture.Options, NayaxSalesHistoryImportFixture.BusinessA))
            await Eligibility(db).Handle(CancellationToken.None);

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

        Assert.Equal(new SalesHistoryReminderState(true, null, null, null, null), state);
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

        // The recorded facts are answered with who recorded them, as the issue asks.
        var owner = new SalesHistoryReminderActor(Owner.DirectoryTenantId, Owner.ObjectId);
        Assert.Equal(scenario == "first-import-recorded" ? owner : null, state.FirstSalesImportBy);
        Assert.Equal(scenario == "dismissed" ? owner : null, state.DismissedBy);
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
        AppDbContext db,
        bool connected = true,
        Inventory.Application.Subscriptions.CurrentPlan? plan = null,
        DateTime? clockAt = null) =>
        new(
            new EfSalesHistoryReminderStore(db),
            connected
                ? new FakeNayaxConnectionStore("operator-1", "token", NayaxConnectionStatus.Ready)
                : new FakeNayaxConnectionStore(),
            plan ?? TestCurrentPlan.Unrestricted(),
            new FakeClock(clockAt ?? ImportedAt));

    /// <summary>The real inventory-cost drain over <paramref name="db"/>, with its clock at <paramref name="at"/>.</summary>
    private static Task<InventoryCostRebuildDrainResult> DrainAsync(
        AppDbContext db, DateTime at, IRebuildProductCost? rebuild = null)
    {
        var replay = rebuild ?? TestCostingUseCases.Rebuild(db);

        return new EfLatestNayaxSalesStore(
                db,
                TestCostingUseCases.CostSale(db, replay),
                replay,
                new EfNayaxProductLinkStore(db),
                new FakeClock(at))
            .RebuildInventoryCostsAsync(CancellationToken.None);
    }

    /// <summary>
    /// Stands in for a drain that ran and saved the job's cost replays but whose settlement never
    /// ran - the process stopped first. It removes the pending rows, which is the only thing the
    /// credit waits on; the costs themselves are not the subject of these cases.
    /// </summary>
    private static async Task MarkCostWorkDrainedAsync(NayaxSalesHistoryImportFixture fixture)
    {
        await using var db = fixture.Unrestricted();
        await db.PendingInventoryCostRebuilds.IgnoreQueryFilters().ExecuteDeleteAsync();
    }

    /// <summary>The real job processor, with its job store and first-import recorder replaceable.</summary>
    private static ProcessNayaxSalesHistoryImportJob Process(
        NayaxSalesHistoryImportFixture fixture,
        AppDbContext db,
        INayaxSalesHistoryImportJobStore? jobs = null,
        IFirstSalesImportRecorder? firstImport = null) =>
        new(
            jobs ?? NayaxSalesHistoryImportFixture.Jobs(db),
            NayaxSalesHistoryImportFixture.Reader(),
            new EfNayaxSalesImportStore(db),
            new NayaxSalesHistoryBatchCosting(
                TestCostingUseCases.SaleCostingStore(db, fixture.Clock), new EfInventoryCostLedgerStore(db)),
            new EfNayaxProductLinkStore(db),
            new EfPendingInventoryCostRebuildStore(db, fixture.Clock),
            new EfNayaxSalesImportTransactions(db),
            new SqliteSalesDateRangeStatistics(db),
            fixture.Clock,
            firstImport ?? new FirstSalesImportRecorder(
                new EfSalesHistoryReminderStore(db), FakeAuthenticatedActorAccessor.NotAuthenticated(), fixture.Clock));

    /// <summary>
    /// Puts job <paramref name="jobId"/> in the state the migration leaves every job that finished
    /// before the first-import fact existed: Completed, but not marked as creditable.
    /// </summary>
    private static async Task MarkCompletedBeforeTheUpgradeAsync(NayaxSalesHistoryImportFixture fixture, int jobId)
    {
        await using var db = fixture.Unrestricted();
        await db.NayaxSalesHistoryImportJobs
            .IgnoreQueryFilters()
            .Where(job => job.Id == jobId)
            .ExecuteUpdateAsync(setters => setters.SetProperty(job => job.CreditsFirstSalesImport, false));
    }

    /// <summary>Makes <paramref name="member"/> the stored submitter of job <paramref name="jobId"/>.</summary>
    private static async Task SetSubmitterAsync(
        NayaxSalesHistoryImportFixture fixture, int jobId, ActorIdentity member)
    {
        await using var db = fixture.Unrestricted();
        await db.NayaxSalesHistoryImportJobs
            .IgnoreQueryFilters()
            .Where(job => job.Id == jobId)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(job => job.UploadedByDirectoryTenantId, member.DirectoryTenantId)
                .SetProperty(job => job.UploadedByObjectId, member.ObjectId));
    }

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

    /// <summary>
    /// The real job store, except that another writer's drain runs and saves the job's staged cost
    /// replays just before the job is recorded Completed.
    /// </summary>
    private sealed class DrainBeforeCompleteJobStore(
        INayaxSalesHistoryImportJobStore inner, Func<Task> drain) : INayaxSalesHistoryImportJobStore
    {
        public Task<NayaxSalesHistoryImportJobCreateResult> CreateAsync(
            NewNayaxSalesHistoryImportJob job, CancellationToken cancellationToken) =>
            inner.CreateAsync(job, cancellationToken);

        public Task<IReadOnlyList<NayaxSalesHistoryImportJobSummary>> ListRecentAsync(
            int limit, CancellationToken cancellationToken) =>
            inner.ListRecentAsync(limit, cancellationToken);

        public Task<NayaxSalesHistoryImportJobClaimResult> ClaimAsync(
            int jobId, int maxAttempts, CancellationToken cancellationToken) =>
            inner.ClaimAsync(jobId, maxAttempts, cancellationToken);

        public Task SaveProgressAsync(
            int jobId, NayaxSalesHistoryImportProgress progress, CancellationToken cancellationToken) =>
            inner.SaveProgressAsync(jobId, progress, cancellationToken);

        public async Task CompleteAsync(int jobId, DateTime finishedAtUtc, CancellationToken cancellationToken)
        {
            await drain();
            await inner.CompleteAsync(jobId, finishedAtUtc, cancellationToken);
        }

        public Task FailAsync(
            int jobId, string reason, DateTime finishedAtUtc, CancellationToken cancellationToken) =>
            inner.FailAsync(jobId, reason, finishedAtUtc, cancellationToken);

        public Task RequeueAsync(int jobId, string reason, CancellationToken cancellationToken) =>
            inner.RequeueAsync(jobId, reason, cancellationToken);
    }

    /// <summary>A recorder whose settlement fails, as a database refusing the write would.</summary>
    private sealed class ThrowingFirstSalesImportRecorder : IFirstSalesImportRecorder
    {
        public Task RecordForCurrentActorAsync(CancellationToken cancellationToken) =>
            throw new InvalidOperationException("Fictional failure writing the first-import fact.");

        public Task SettleCompletedHistoryImportAsync(CancellationToken cancellationToken) =>
            throw new InvalidOperationException("Fictional failure writing the first-import fact.");
    }

    /// <summary>The real store, except that its settlement fails as a refused write would.</summary>
    private sealed class SettlementFailingStore(ISalesHistoryReminderStore inner) : ISalesHistoryReminderStore
    {
        public Task<SalesHistoryReminderFacts> GetAsync(CancellationToken cancellationToken) =>
            inner.GetAsync(cancellationToken);

        public Task<bool> RecordFirstSalesImportAsync(
            ActorIdentity importedBy, DateTime importedAtUtc, CancellationToken cancellationToken) =>
            inner.RecordFirstSalesImportAsync(importedBy, importedAtUtc, cancellationToken);

        public Task<bool> SettleCompletedHistoryImportAsync(DateTime settledAtUtc, CancellationToken cancellationToken) =>
            throw new InvalidOperationException("Fictional failure writing the first-import fact.");

        public Task<bool> DismissAsync(
            ActorIdentity dismissedBy, DateTime dismissedAtUtc, CancellationToken cancellationToken) =>
            inner.DismissAsync(dismissedBy, dismissedAtUtc, cancellationToken);
    }
}
