using Inventory.Application.Feedback.Retention;
using Inventory.Infrastructure.Feedback;
using Xunit;

namespace InventoryApi.Tests.Infrastructure.Feedback;

/// <summary>
/// The real waiting and the real elapsed-time reading behind <see cref="IFeedbackRetentionSchedule"/>
/// (issue #1434).
///
/// <para>The reading is what keeps the sweep's cadence fixed: the runner waits the rest of the
/// interval rather than a whole new one, so the reading must be <strong>monotonic</strong> - a clock
/// that can go backwards (a wall clock being corrected, or a daylight-saving change) would hand the
/// runner a negative or an absurd duration and put the next sweep a day out of place.</para>
/// </summary>
public class SystemFeedbackRetentionScheduleTests
{
    /// <summary>
    /// Time only moves forward, and it moves: two readings either side of a real wait are ordered and
    /// differ by at least most of that wait.
    /// </summary>
    [Fact]
    public async Task The_elapsed_reading_only_moves_forward()
    {
        var schedule = new SystemFeedbackRetentionSchedule();

        var before = schedule.Elapsed;
        await schedule.DelayAsync(TimeSpan.FromMilliseconds(30), CancellationToken.None);
        var after = schedule.Elapsed;

        Assert.True(before >= TimeSpan.Zero, $"the first reading was {before}");
        Assert.True(after >= before + TimeSpan.FromMilliseconds(10), $"{before} then {after}");
    }

    /// <summary>
    /// Nothing to wait for is not a wait: an overrunning sweep asks for no delay at all, and the
    /// adapter must not turn that into a scheduler round trip.
    /// </summary>
    [Fact]
    public void A_delay_of_zero_or_less_completes_without_waiting()
    {
        var schedule = new SystemFeedbackRetentionSchedule();

        Assert.True(schedule.DelayAsync(TimeSpan.Zero, CancellationToken.None).IsCompletedSuccessfully);
        Assert.True(
            schedule
                .DelayAsync(TimeSpan.FromSeconds(-1), CancellationToken.None)
                .IsCompletedSuccessfully);
    }

    /// <summary>A real wait still ends when the host stops.</summary>
    [Fact]
    public async Task A_real_wait_ends_on_cancellation()
    {
        using var cancellation = new CancellationTokenSource();
        var schedule = new SystemFeedbackRetentionSchedule();

        var waiting = schedule.DelayAsync(TimeSpan.FromHours(24), cancellation.Token);
        await cancellation.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => waiting);
    }
}
