using Inventory.Application.Feedback.Retention;
using Inventory.Application.Time;
using Inventory.Domain.Feedback;
using Xunit;

namespace Inventory.UnitTests.Application.Feedback;

/// <summary>
/// Decision D6's reply-email erasure as the Application layer arranges it (issue #1434): the cutoff it
/// asks the store for, how a long backlog is stepped through, and how one sweep treats every business
/// and one business's failure.
///
/// <para>Nothing here touches a database: what is asserted is the <em>arrangement</em> - one cutoff
/// per business however many steps it takes, a second run that erases nothing, and a sweep that one
/// business's trouble cannot stop. The rule itself is
/// <see cref="CustomerFeedbackRetentionPolicy"/>'s and the statement is the adapter's.</para>
/// </summary>
public class FeedbackReplyEmailRetentionTests
{
    private static readonly DateTime Now = new(2027, 3, 20, 9, 41, 17, DateTimeKind.Utc);

    private static readonly DateTime Cutoff = Now - CustomerFeedbackRetentionPolicy.ReplyEmailRetention;

    [Fact]
    public async Task One_business_erases_everything_due_against_one_cutoff()
    {
        var store = new FakeStore(due: 3);

        var result = await new EraseResolvedFeedbackReplyEmails(store, new FixedClock(Now))
            .Handle(CancellationToken.None);

        Assert.Equal(new FeedbackReplyEmailErasure(3, 1), result);
        Assert.Equal([Cutoff], store.Cutoffs);
        Assert.Equal(
            [CustomerFeedbackRetentionPolicy.EraseBatchRows],
            store.Bounds.Distinct().ToArray());
    }

    /// <summary>
    /// A business with nothing due costs one statement that erases nothing, which is the ordinary day
    /// for nearly every business.
    /// </summary>
    [Fact]
    public async Task A_business_with_nothing_due_erases_nothing_in_one_step()
    {
        var store = new FakeStore(due: 0);

        Assert.Equal(
            new FeedbackReplyEmailErasure(0, 1),
            await new EraseResolvedFeedbackReplyEmails(store, new FixedClock(Now)).Handle(CancellationToken.None));
    }

    /// <summary>
    /// A backlog longer than one step is erased in bounded steps, and <strong>every step compares
    /// against the cutoff the run started with</strong>. Reading the clock per step would compare the
    /// last step against a later instant than the first - erasing, in principle, items that were not
    /// yet due when the run began.
    /// </summary>
    [Fact]
    public async Task A_long_backlog_is_stepped_through_against_the_same_cutoff()
    {
        var store = new FakeStore(due: (2 * CustomerFeedbackRetentionPolicy.EraseBatchRows) + 7);

        var result = await new EraseResolvedFeedbackReplyEmails(store, new FixedClock(Now))
            .Handle(CancellationToken.None);

        Assert.Equal(
            new FeedbackReplyEmailErasure((2 * CustomerFeedbackRetentionPolicy.EraseBatchRows) + 7, 3),
            result);
        Assert.Equal(3, store.Cutoffs.Count);
        Assert.All(store.Cutoffs, cutoff => Assert.Equal(Cutoff, cutoff));
    }

    /// <summary>
    /// A backlog that is an exact multiple of the step bound takes one more step, which finds nothing.
    /// That extra step is deliberate: a full step is the one answer that cannot distinguish "exactly
    /// this many were due" from "more are waiting", and stopping on it would leave the rest until
    /// tomorrow.
    /// </summary>
    [Fact]
    public async Task An_exact_multiple_of_the_bound_asks_once_more_and_finds_nothing()
    {
        var store = new FakeStore(due: CustomerFeedbackRetentionPolicy.EraseBatchRows);

        Assert.Equal(
            new FeedbackReplyEmailErasure(CustomerFeedbackRetentionPolicy.EraseBatchRows, 2),
            await new EraseResolvedFeedbackReplyEmails(store, new FixedClock(Now)).Handle(CancellationToken.None));
    }

    /// <summary>
    /// Running it twice erases nothing the second time: an item with no address is not due, so the
    /// second run is a single statement that changes nothing. That is the idempotence the issue asks
    /// for, and it is why a restart mid-sweep is safe.
    /// </summary>
    [Fact]
    public async Task A_second_run_over_the_same_business_erases_nothing()
    {
        var store = new FakeStore(due: 4);
        var useCase = new EraseResolvedFeedbackReplyEmails(store, new FixedClock(Now));

        await useCase.Handle(CancellationToken.None);

        Assert.Equal(new FeedbackReplyEmailErasure(0, 1), await useCase.Handle(CancellationToken.None));
    }

    /// <summary>
    /// One sweep runs for every business the enumeration answered with, in its own scope, and reports
    /// the total it erased. Each scope is disposed, which is what ends that business's
    /// <c>AppDbContext</c>.
    /// </summary>
    [Fact]
    public async Task A_sweep_runs_for_every_business_in_its_own_scope()
    {
        var scopes = new FakeScopes([7, 9, 11]) { ErasedPerBusiness = 2 };

        var sweep = await Runner(scopes).SweepOnceAsync(CancellationToken.None);

        Assert.Equal(new FeedbackRetentionSweep(3, 6, 0, null), sweep);
        Assert.Equal([7, 9, 11], scopes.Swept);
        Assert.Equal(3, scopes.Disposed);
    }

    /// <summary>
    /// One business's failure is logged and the sweep continues: the promise to the other businesses'
    /// customers does not depend on this one's database behaving, and the next day's sweep is this
    /// business's retry.
    /// </summary>
    [Fact]
    public async Task One_business_failing_never_stops_the_others()
    {
        var scopes = new FakeScopes([1, 2, 3]) { ErasedPerBusiness = 1, FailFor = 2 };
        var log = new FakeLog();

        var sweep = await Runner(scopes, log).SweepOnceAsync(CancellationToken.None);

        Assert.Equal(new FeedbackRetentionSweep(3, 2, 1, null), sweep);
        Assert.Equal([1, 2, 3], scopes.Swept);
        Assert.Equal([(2, nameof(InvalidOperationException))], log.Failures);
        // The scope is still disposed for the business that failed, so its context does not leak.
        Assert.Equal(3, scopes.Disposed);
    }

    /// <summary>
    /// A sweep that cannot find out which businesses there are ran for nobody and erased nothing, and
    /// says so rather than looking like a clean sweep of zero businesses.
    /// </summary>
    [Fact]
    public async Task A_failed_business_enumeration_sweeps_nobody()
    {
        var scopes = new FakeScopes([1, 2]) { FailTheList = true };
        var log = new FakeLog();

        var sweep = await Runner(scopes, log).SweepOnceAsync(CancellationToken.None);

        Assert.Equal(new FeedbackRetentionSweep(0, 0, 0, nameof(InvalidOperationException)), sweep);
        Assert.Empty(scopes.Swept);
        Assert.Equal([nameof(InvalidOperationException)], log.ListFailures);
    }

    /// <summary>
    /// Only a business that had something due gets its own log line; a quiet day is the sweep's two
    /// lines and nothing else.
    /// </summary>
    [Fact]
    public async Task Only_a_business_that_erased_something_gets_its_own_line()
    {
        var scopes = new FakeScopes([4, 5]) { ErasedPerBusiness = 0, ErasedFor = (5, 3) };
        var log = new FakeLog();

        await Runner(scopes, log).SweepOnceAsync(CancellationToken.None);

        Assert.Equal([(5, 3)], log.Erasures);
        Assert.Equal([(2, 3)], log.Completions);
    }

    /// <summary>
    /// Shutdown stops a sweep between businesses rather than rushing it. The businesses not reached
    /// keep their due addresses until the next sweep, which erases them then - the rule is "everything
    /// that is due", not "the items this run happened to see".
    /// </summary>
    [Fact]
    public async Task Cancellation_stops_a_sweep_between_businesses()
    {
        using var cancellation = new CancellationTokenSource();
        var scopes = new FakeScopes([1, 2, 3]) { ErasedPerBusiness = 1 };
        scopes.OnSwept = _ => cancellation.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => Runner(scopes).SweepOnceAsync(cancellation.Token));

        Assert.Equal([1], scopes.Swept);
    }

    /// <summary>
    /// The loop runs a sweep on start-up - after the start-up delay - and then once a day, and ends
    /// only on cancellation. The delays are the runner's published ones, so a change to the cadence
    /// changes this assertion too rather than passing quietly. This is the instantaneous sweep; the
    /// two tests below it are the ones that take time.
    /// </summary>
    [Fact]
    public async Task The_loop_sweeps_after_the_startup_delay_and_then_daily()
    {
        using var cancellation = new CancellationTokenSource();
        var scopes = new FakeScopes([1]);
        var schedule = new FakeSchedule(cancellation);
        var log = new FakeLog();

        await new FeedbackReplyEmailRetentionRunner(scopes, schedule, log).RunAsync(cancellation.Token);

        // The start-up delay, then the first sweep, then the daily delay (which cancels, ending it).
        Assert.Equal(
            [FeedbackReplyEmailRetentionRunner.FirstSweepDelay, FeedbackReplyEmailRetentionRunner.SweepInterval],
            schedule.Delays);
        Assert.Equal([1], scopes.Swept);
        Assert.Equal(1, log.Started);
        Assert.Equal(1, log.Stopped);
    }

    /// <summary>
    /// A sweep that took a quarter of an hour waits the <strong>rest</strong> of the day, not another
    /// whole one. Waiting the full interval after each sweep would put every sweep later than the last
    /// by however long it took, and that drift accumulates until "at least once a day" is no longer
    /// true - which is exactly the requirement this cadence exists to keep.
    /// </summary>
    [Fact]
    public async Task A_sweep_that_took_a_quarter_of_an_hour_waits_the_rest_of_the_day()
    {
        using var cancellation = new CancellationTokenSource();
        var schedule = new FakeSchedule(cancellation);
        var scopes = new FakeScopes([1]);
        scopes.OnSwept = _ => schedule.Advance(TimeSpan.FromMinutes(15));

        await new FeedbackReplyEmailRetentionRunner(scopes, schedule, new FakeLog()).RunAsync(
            cancellation.Token);

        Assert.Equal(
            [
                FeedbackReplyEmailRetentionRunner.FirstSweepDelay,
                TimeSpan.FromHours(23) + TimeSpan.FromMinutes(45),
            ],
            schedule.Delays);
        Assert.Equal([1], scopes.Swept);
    }

    /// <summary>
    /// A sweep that took the whole interval or longer is followed by the next one at once, and the
    /// interval it overran is <strong>not</strong> replayed as a queue of missed sweeps: there is
    /// nothing to catch up on, because each sweep erases everything that is due by then. Sweeps stay
    /// serial - the next one starts when the last one has finished, never beside it.
    /// </summary>
    [Fact]
    public async Task A_sweep_that_overran_the_interval_starts_the_next_one_at_once()
    {
        using var cancellation = new CancellationTokenSource();
        var schedule = new FakeSchedule();
        var scopes = new FakeScopes([1]);
        var sweeps = 0;
        scopes.OnSwept = _ =>
        {
            schedule.Advance(TimeSpan.FromHours(25));
            if (++sweeps == 2) cancellation.Cancel();
        };

        await new FeedbackReplyEmailRetentionRunner(scopes, schedule, new FakeLog()).RunAsync(
            cancellation.Token);

        // The start-up delay is the only wait there ever was, and the hour of overrun bought one more
        // sweep rather than two.
        Assert.Equal([FeedbackReplyEmailRetentionRunner.FirstSweepDelay], schedule.Delays);
        Assert.Equal([1, 1], scopes.Swept);
    }

    /// <summary>
    /// Cancellation still ends the loop when an overrunning sweep leaves nothing to wait for, which is
    /// the one path where shutdown is not observed by a delay. A host that asked to stop is not owed
    /// another sweep first.
    /// </summary>
    [Fact]
    public async Task Cancellation_ends_an_overrunning_loop_that_never_waits()
    {
        using var cancellation = new CancellationTokenSource();
        var schedule = new FakeSchedule();
        var scopes = new FakeScopes([1]);
        var log = new FakeLog();
        scopes.OnSwept = _ =>
        {
            schedule.Advance(FeedbackReplyEmailRetentionRunner.SweepInterval);
            cancellation.Cancel();
        };

        await new FeedbackReplyEmailRetentionRunner(scopes, schedule, log).RunAsync(cancellation.Token);

        Assert.Equal([1], scopes.Swept);
        Assert.Equal([FeedbackReplyEmailRetentionRunner.FirstSweepDelay], schedule.Delays);
        Assert.Equal(1, log.Stopped);
    }

    /// <summary>
    /// The wait after a sweep is the rest of the interval measured from when that sweep
    /// <em>started</em>, and never a negative one.
    /// </summary>
    [Fact]
    public void The_wait_after_a_sweep_is_the_rest_of_the_interval()
    {
        Assert.Equal(
            FeedbackReplyEmailRetentionRunner.SweepInterval,
            FeedbackReplyEmailRetentionRunner.WaitAfterSweep(TimeSpan.Zero));
        Assert.Equal(
            TimeSpan.FromHours(23) + TimeSpan.FromMinutes(45),
            FeedbackReplyEmailRetentionRunner.WaitAfterSweep(TimeSpan.FromMinutes(15)));
        Assert.Equal(
            TimeSpan.Zero,
            FeedbackReplyEmailRetentionRunner.WaitAfterSweep(
                FeedbackReplyEmailRetentionRunner.SweepInterval));
        Assert.Equal(
            TimeSpan.Zero,
            FeedbackReplyEmailRetentionRunner.WaitAfterSweep(TimeSpan.FromHours(30)));
    }

    /// <summary>
    /// "At least once a day and on start-up" in the two numbers that decide it, so neither can drift
    /// without a test saying so.
    /// </summary>
    [Fact]
    public void The_cadence_is_daily_and_the_first_sweep_is_shortly_after_startup()
    {
        Assert.Equal(TimeSpan.FromHours(24), FeedbackReplyEmailRetentionRunner.SweepInterval);
        Assert.True(FeedbackReplyEmailRetentionRunner.FirstSweepDelay > TimeSpan.Zero);
        Assert.True(FeedbackReplyEmailRetentionRunner.FirstSweepDelay < TimeSpan.FromMinutes(10));
    }

    private static FeedbackReplyEmailRetentionRunner Runner(FakeScopes scopes, FakeLog? log = null) =>
        new(scopes, new FakeSchedule(), log ?? new FakeLog());

    /// <summary>
    /// A store holding a number of due addresses, which it erases in bounded steps exactly as the real
    /// statement does, and which records every cutoff and bound it was asked with.
    /// </summary>
    private sealed class FakeStore : IFeedbackReplyEmailRetentionStore
    {
        private int _due;

        public FakeStore(int due)
        {
            _due = due;
        }

        public List<DateTime> Cutoffs { get; } = [];

        public List<int> Bounds { get; } = [];

        public Task<int> EraseRepliesResolvedOnOrBeforeAsync(
            DateTime cutoffUtc, int maxRows, CancellationToken cancellationToken)
        {
            Cutoffs.Add(cutoffUtc);
            Bounds.Add(maxRows);

            var erased = Math.Min(_due, maxRows);
            _due -= erased;
            return Task.FromResult(erased);
        }
    }

    private sealed class FakeScopes : IFeedbackRetentionScopes
    {
        private readonly IReadOnlyList<int> _businessIds;

        public FakeScopes(IReadOnlyList<int> businessIds)
        {
            _businessIds = businessIds;
        }

        public List<int> Swept { get; } = [];

        public int Disposed { get; private set; }

        public int ErasedPerBusiness { get; init; }

        public (int BusinessId, int Erased)? ErasedFor { get; init; }

        public int? FailFor { get; init; }

        public bool FailTheList { get; init; }

        public Action<int>? OnSwept { get; set; }

        public Task<IReadOnlyList<int>> ListBusinessIdsAsync(CancellationToken cancellationToken) =>
            FailTheList
                ? throw new InvalidOperationException("the business list is unavailable")
                : Task.FromResult(_businessIds);

        public IFeedbackRetentionBusinessScope CreateForBusiness(int businessId) =>
            new Scope(this, businessId);

        private sealed class Scope : IFeedbackRetentionBusinessScope
        {
            private readonly FakeScopes _owner;
            private readonly int _businessId;

            public Scope(FakeScopes owner, int businessId)
            {
                _owner = owner;
                _businessId = businessId;
            }

            public Task<FeedbackReplyEmailErasure> EraseAsync(CancellationToken cancellationToken)
            {
                _owner.Swept.Add(_businessId);
                _owner.OnSwept?.Invoke(_businessId);

                if (_owner.FailFor == _businessId)
                    throw new InvalidOperationException("this business's erasure failed");

                var erased = _owner.ErasedFor is { } only && only.BusinessId == _businessId
                    ? only.Erased
                    : _owner.ErasedPerBusiness;

                return Task.FromResult(new FeedbackReplyEmailErasure(erased, 1));
            }

            public ValueTask DisposeAsync()
            {
                _owner.Disposed++;
                return ValueTask.CompletedTask;
            }
        }
    }

    /// <summary>
    /// A schedule that records what it was asked to wait and never waits, and whose monotonic reading
    /// the test moves by hand: a delay moves it by the delay, and <see cref="Advance"/> is how a test
    /// gives a sweep a duration. Given a token source it cancels on the second delay, which is how the
    /// loop is driven through exactly one sweep.
    /// </summary>
    private sealed class FakeSchedule : IFeedbackRetentionSchedule
    {
        private readonly CancellationTokenSource? _cancelAfterFirstSweep;

        public FakeSchedule(CancellationTokenSource? cancelAfterFirstSweep = null)
        {
            _cancelAfterFirstSweep = cancelAfterFirstSweep;
        }

        public List<TimeSpan> Delays { get; } = [];

        public TimeSpan Elapsed { get; private set; }

        public void Advance(TimeSpan by) => Elapsed += by;

        public Task DelayAsync(TimeSpan delay, CancellationToken cancellationToken)
        {
            Delays.Add(delay);
            Advance(delay);

            if (_cancelAfterFirstSweep is not null && Delays.Count > 1)
            {
                _cancelAfterFirstSweep.Cancel();
                cancellationToken.ThrowIfCancellationRequested();
            }

            return Task.CompletedTask;
        }
    }

    private sealed class FakeLog : IFeedbackRetentionLog
    {
        public int Started { get; private set; }

        public int Stopped { get; private set; }

        public List<(int BusinessId, int Erased)> Erasures { get; } = [];

        public List<(int Businesses, int Erased)> Completions { get; } = [];

        public List<(int BusinessId, string FailureType)> Failures { get; } = [];

        public List<string> ListFailures { get; } = [];

        public void RetentionStarted() => Started++;

        public void RetentionStopped() => Stopped++;

        public void SweepStarted(int businesses)
        {
        }

        public void SweepCompleted(int businesses, int erased) => Completions.Add((businesses, erased));

        public void BusinessErased(int businessId, FeedbackReplyEmailErasure erasure) =>
            Erasures.Add((businessId, erasure.Erased));

        public void BusinessFailed(int businessId, string failureType) =>
            Failures.Add((businessId, failureType));

        public void BusinessListFailed(string failureType) => ListFailures.Add(failureType);
    }

    private sealed class FixedClock(DateTime utcNow) : IClock
    {
        public DateTime UtcNow { get; } = utcNow;
    }
}
