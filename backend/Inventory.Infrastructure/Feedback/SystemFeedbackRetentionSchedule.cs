using System.Diagnostics;
using Inventory.Application.Feedback.Retention;

namespace Inventory.Infrastructure.Feedback;

/// <summary>
/// The real waiting behind <see cref="IFeedbackRetentionSchedule"/> (issue #1434):
/// <see cref="Task.Delay(TimeSpan, CancellationToken)"/> and the process's own monotonic tick count,
/// and nothing else.
///
/// <para>It is an adapter for the reason <c>SystemNayaxSalesReconciliationSchedule</c> is one - so the
/// runner's start-up delay and daily cadence can be asserted without a test waiting a day - and it is
/// deliberately this small: every decision about <em>how long</em> belongs to
/// <see cref="FeedbackReplyEmailRetentionRunner"/>.</para>
///
/// <para><see cref="Elapsed"/> is <see cref="Stopwatch"/>'s tick count rather than
/// <see cref="DateTime.UtcNow"/> on purpose: the runner subtracts two readings to find out how long a
/// sweep took, and a wall clock that NTP corrects or daylight saving moves would make that difference
/// wrong in exactly the way that puts the next sweep a day out of place. The origin it counts from is
/// arbitrary and private, which is all the runner needs.</para>
/// </summary>
public sealed class SystemFeedbackRetentionSchedule : IFeedbackRetentionSchedule
{
    private readonly long _origin = Stopwatch.GetTimestamp();

    /// <inheritdoc />
    public TimeSpan Elapsed => Stopwatch.GetElapsedTime(_origin);

    /// <inheritdoc />
    public Task DelayAsync(TimeSpan delay, CancellationToken cancellationToken) =>
        delay <= TimeSpan.Zero
            ? Task.CompletedTask
            : Task.Delay(delay, cancellationToken);
}
