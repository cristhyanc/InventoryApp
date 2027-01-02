namespace Inventory.Application.Feedback.Retention;

/// <summary>
/// How the reply-email erasure waits, behind a port so its cadence can be driven by a test rather
/// than by elapsed time (issue #1434) - the shape <c>INayaxSalesReconciliationSchedule</c> has.
/// </summary>
public interface IFeedbackRetentionSchedule
{
    /// <summary>Waits <paramref name="delay"/>, or until the host stops.</summary>
    Task DelayAsync(TimeSpan delay, CancellationToken cancellationToken);

    /// <summary>
    /// How long this schedule has been running, from an arbitrary origin: a <strong>monotonic</strong>
    /// reading, whose only guarantee - and the only one the runner needs - is that it never goes
    /// backwards and never jumps.
    ///
    /// <para>It is deliberately not a wall clock. The runner subtracts two readings to find out how
    /// long a sweep took, and a wall clock that is corrected by NTP or moved by a daylight-saving
    /// change would make that difference negative or absurd and put the next sweep a day out of place.
    /// It is on this port rather than on a second one because it answers the same question the port
    /// already exists for - when the next sweep is due - and a test drives both by hand.</para>
    /// </summary>
    TimeSpan Elapsed { get; }
}

/// <summary>What one sweep over every business did (issue #1434).</summary>
/// <param name="Businesses">How many businesses the enumeration answered with.</param>
/// <param name="Erased">How many reply addresses were erased across all of them.</param>
/// <param name="Failed">How many businesses' erasures ended on a failure.</param>
/// <param name="ListFailure">
/// The type name of the failure the business enumeration ended on, or <see langword="null"/>. A sweep
/// that could not find out who there was ran for nobody and erased nothing.
/// </param>
public sealed record FeedbackRetentionSweep(int Businesses, int Erased, int Failed, string? ListFailure);

/// <summary>
/// The daily schedule of decision D6's reply-email erasure (issue #1434, fourth child of #1424):
/// every business, one at a time, shortly after start-up and then once a day.
///
/// <para><strong>The promise holds without anybody doing anything.</strong> That is the whole point of
/// the issue: the Privacy Policy says a reply address is erased 90 days after the business marked the
/// feedback Resolved, and nothing in the inbox, the public form or any operator action does it. A
/// business that never signs in again still keeps that promise to the people who sent it
/// feedback.</para>
///
/// <para><strong>One business at a time, on purpose.</strong> The production store is a single SQLite
/// file with one writer (docs/architecture.md § SQLite operating assumptions), so running businesses
/// in parallel would contend for that one writer for no gain: a day is a long time and nothing is
/// waiting on this.</para>
///
/// <para><strong>One business's failure never stops the others.</strong> This loop catches anything a
/// business's erasure raises, logs its type and moves to the next - so a locked database or a row a
/// foreign key refuses costs the others nothing, and the next day's sweep is that business's retry.
/// The <em>only</em> thing that ends the loop is cancellation.</para>
///
/// <para><strong>It is in-process, which is the current decision rather than an oversight.</strong>
/// docs/architecture.md § Azure Functions and background workloads is explicit about scheduled work:
/// put the rule in <c>Inventory.Application</c> behind narrow ports and invoke it from the thinnest
/// possible adapter. This runs beside the four hosted services already in the API process, which keeps
/// one writer on the one database file and needs no second host, identity or configuration surface.
/// App Service <strong>Always On</strong> is the human prerequisite that keeps the process alive to
/// sweep.</para>
///
/// <para><strong>The first sweep is shortly after start-up</strong> rather than immediately: a
/// deployment restart is exactly when the API is busiest serving the requests that were waiting for
/// it, and an erasure that is due today is not due this minute.</para>
///
/// <para><strong>After that it is every 24 hours measured from when a sweep <em>starts</em></strong>,
/// not from when it ends: the wait afterwards is the rest of the interval, so a sweep that began at
/// 09:00 and took fifteen minutes waits 23 hours 45 minutes and the next one also begins at 09:00.
/// Waiting the whole interval after each sweep instead would move every sweep later than the last by
/// however long it took, and that drift accumulates until "at least once a day" - the thing issue
/// #1434 asks for - is no longer true. The duration is measured with the schedule's monotonic reading
/// rather than a wall clock, so a clock correction cannot move a sweep.</para>
///
/// <para><strong>Sweeps stay serial, and nothing is replayed.</strong> A sweep that took the whole
/// interval or longer is followed by the next one as soon as it finishes - never beside it - and the
/// intervals it overran are not replayed as a queue of missed sweeps. There is nothing to catch up on:
/// each sweep erases everything that is due by the time it runs, so a missed or delayed day costs
/// nothing but the delay itself.</para>
/// </summary>
public sealed class FeedbackReplyEmailRetentionRunner
{
    /// <summary>
    /// How long after start-up the first sweep runs: about three minutes, after the other background
    /// workers' own first looks, so a restart is not several of them competing for the one write lock
    /// while the API serves the requests that were waiting for it.
    /// </summary>
    public static readonly TimeSpan FirstSweepDelay = TimeSpan.FromMinutes(3);

    /// <summary>
    /// How long between the <em>starts</em> of two sweeps: 24 hours, which is the "at least once a
    /// day" the issue asks for.
    /// </summary>
    public static readonly TimeSpan SweepInterval = TimeSpan.FromHours(24);

    private readonly IFeedbackRetentionScopes _scopes;
    private readonly IFeedbackRetentionSchedule _schedule;
    private readonly IFeedbackRetentionLog _log;

    public FeedbackReplyEmailRetentionRunner(
        IFeedbackRetentionScopes scopes,
        IFeedbackRetentionSchedule schedule,
        IFeedbackRetentionLog log)
    {
        _scopes = scopes;
        _schedule = schedule;
        _log = log;
    }

    /// <summary>
    /// Sweeps until <paramref name="stoppingToken"/> is cancelled.
    ///
    /// <para>Public and driveable so it can be exercised as what it is - a loop with a beginning and
    /// an end - rather than through a hosted service's start/stop timing, exactly as
    /// <c>NayaxSalesReconciliationRunner.RunAsync</c> and
    /// <c>MemberProfileRefreshWorker.DrainAsync</c> are.</para>
    /// </summary>
    public async Task RunAsync(CancellationToken stoppingToken)
    {
        _log.RetentionStarted();

        try
        {
            await _schedule.DelayAsync(FirstSweepDelay, stoppingToken).ConfigureAwait(false);

            while (!stoppingToken.IsCancellationRequested)
            {
                var startedAt = _schedule.Elapsed;

                await SweepOnceAsync(stoppingToken).ConfigureAwait(false);

                // The rest of the interval the sweep started in, so the next one starts a day after
                // this one started rather than a day after it finished. An overrunning sweep leaves
                // nothing to wait for and the next one begins at once - the loop's own condition is
                // what notices shutdown then, since there is no delay to cancel.
                var wait = WaitAfterSweep(_schedule.Elapsed - startedAt);

                if (wait > TimeSpan.Zero)
                    await _schedule.DelayAsync(wait, stoppingToken).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Shutdown. Everything already erased stays erased, and a business not reached is simply
            // swept by the next process to run this: the rule is "everything that is due", not "the
            // items this run happened to see".
        }
        finally
        {
            _log.RetentionStopped();
        }
    }

    /// <summary>
    /// How long to wait after a sweep that took <paramref name="sweepDuration"/>: the rest of
    /// <see cref="SweepInterval"/>, or nothing at all when the sweep has already spent it.
    ///
    /// <para>Never negative, and never more than one interval however long the sweep overran: the next
    /// sweep is one sweep, not one for each interval that passed while the last was running.</para>
    /// </summary>
    public static TimeSpan WaitAfterSweep(TimeSpan sweepDuration)
    {
        var remaining = SweepInterval - sweepDuration;

        return remaining > TimeSpan.Zero ? remaining : TimeSpan.Zero;
    }

    /// <summary>One sweep: every business, in turn. Public so a test can drive exactly one.</summary>
    public async Task<FeedbackRetentionSweep> SweepOnceAsync(CancellationToken cancellationToken)
    {
        IReadOnlyList<int> businessIds;
        try
        {
            businessIds = await _scopes.ListBusinessIdsAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (NotCancellation(exception, cancellationToken))
        {
            _log.BusinessListFailed(exception.GetType().Name);
            return new FeedbackRetentionSweep(0, 0, 0, exception.GetType().Name);
        }

        _log.SweepStarted(businessIds.Count);

        var erased = 0;
        var failed = 0;

        foreach (var businessId in businessIds)
        {
            // Shutdown stops the sweep rather than rushing it. The businesses not reached keep their
            // due addresses until the next sweep, which erases them then.
            cancellationToken.ThrowIfCancellationRequested();

            var result = await EraseAsync(businessId, cancellationToken).ConfigureAwait(false);

            if (result is null)
            {
                failed++;
                continue;
            }

            erased += result.Erased;

            // Only a business that had something due gets its own line: on an ordinary day every
            // business erases nothing, and a line each would bury the sweep that matters.
            if (result.Erased > 0) _log.BusinessErased(businessId, result);
        }

        _log.SweepCompleted(businessIds.Count, erased);
        return new FeedbackRetentionSweep(businessIds.Count, erased, failed, null);
    }

    /// <summary>
    /// One business's erasure in its own scope, or <see langword="null"/> when it failed - caught here
    /// because the alternative is one business ending the whole sweep.
    /// </summary>
    private async Task<FeedbackReplyEmailErasure?> EraseAsync(
        int businessId, CancellationToken cancellationToken)
    {
        try
        {
            await using var scope = _scopes.CreateForBusiness(businessId);

            return await scope.EraseAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (NotCancellation(exception, cancellationToken))
        {
            _log.BusinessFailed(businessId, exception.GetType().Name);
            return null;
        }
    }

    private static bool NotCancellation(Exception exception, CancellationToken cancellationToken) =>
        exception is not OperationCanceledException || !cancellationToken.IsCancellationRequested;
}
