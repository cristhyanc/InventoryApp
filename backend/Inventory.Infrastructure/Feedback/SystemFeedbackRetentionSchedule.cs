using Inventory.Application.Feedback.Retention;

namespace Inventory.Infrastructure.Feedback;

/// <summary>
/// The real waiting behind <see cref="IFeedbackRetentionSchedule"/> (issue #1434):
/// <see cref="Task.Delay(TimeSpan, CancellationToken)"/> and nothing else.
///
/// <para>It is an adapter for the reason <c>SystemNayaxSalesReconciliationSchedule</c> is one - so the
/// runner's start-up delay and daily cadence can be asserted without a test waiting a day - and it is
/// deliberately this small: every decision about <em>how long</em> belongs to
/// <see cref="FeedbackReplyEmailRetentionRunner"/>.</para>
/// </summary>
public sealed class SystemFeedbackRetentionSchedule : IFeedbackRetentionSchedule
{
    /// <inheritdoc />
    public Task DelayAsync(TimeSpan delay, CancellationToken cancellationToken) =>
        delay <= TimeSpan.Zero
            ? Task.CompletedTask
            : Task.Delay(delay, cancellationToken);
}
