using Inventory.Application.Time;
using Inventory.Infrastructure.Feedback;
using Xunit;

namespace InventoryApi.Tests.Adapters;

/// <summary>
/// The in-memory throttle of the anonymous submission route (issue #1425): the per-link, per-client
/// and instance-wide limits, the rolling window, the Retry-After it reports, and that a refused
/// attempt consumes nothing.
/// </summary>
public class InMemoryPublicFeedbackThrottleTests
{
    private static readonly TimeSpan Hour = TimeSpan.FromHours(1);

    [Fact]
    public void The_per_link_limit_refuses_with_the_time_until_the_oldest_attempt_leaves_the_window()
    {
        var clock = new SteppingClock();
        var throttle = new InMemoryPublicFeedbackThrottle(clock, perToken: 2, perClient: 100, perInstance: 100, Hour);

        Assert.True(throttle.TryAcquire("link", "client-1").Allowed);
        clock.Advance(TimeSpan.FromMinutes(10));
        Assert.True(throttle.TryAcquire("link", "client-2").Allowed);

        var refused = throttle.TryAcquire("link", "client-3");

        Assert.False(refused.Allowed);
        Assert.Equal(TimeSpan.FromMinutes(50), refused.RetryAfter);
        Assert.True(throttle.TryAcquire("other-link", "client-3").Allowed);
    }

    [Fact]
    public void The_per_client_limit_spans_every_link()
    {
        var throttle = new InMemoryPublicFeedbackThrottle(new SteppingClock(), perToken: 100, perClient: 2, perInstance: 100, Hour);

        Assert.True(throttle.TryAcquire("link-1", "client").Allowed);
        Assert.True(throttle.TryAcquire("link-2", "client").Allowed);

        Assert.False(throttle.TryAcquire("link-3", "client").Allowed);
        Assert.True(throttle.TryAcquire("link-3", "another-client").Allowed);
    }

    [Fact]
    public void The_instance_ceiling_holds_across_every_link_and_client()
    {
        var throttle = new InMemoryPublicFeedbackThrottle(new SteppingClock(), perToken: 100, perClient: 100, perInstance: 3, Hour);

        for (var i = 0; i < 3; i++)
            Assert.True(throttle.TryAcquire($"link-{i}", $"client-{i}").Allowed);

        Assert.False(throttle.TryAcquire("link-new", "client-new").Allowed);
    }

    [Fact]
    public void A_refused_attempt_consumes_nothing_and_the_window_rolls_on()
    {
        var clock = new SteppingClock();
        var throttle = new InMemoryPublicFeedbackThrottle(clock, perToken: 1, perClient: 2, perInstance: 100, Hour);

        Assert.True(throttle.TryAcquire("link-1", "client").Allowed);
        // Refused by link-1's limit: must not use up the client's second slot.
        Assert.False(throttle.TryAcquire("link-1", "client").Allowed);
        Assert.True(throttle.TryAcquire("link-2", "client").Allowed);

        clock.Advance(Hour);
        Assert.True(throttle.TryAcquire("link-1", "client").Allowed);
    }

    [Fact]
    public void A_released_slot_is_given_back_to_all_three_windows()
    {
        var throttle = new InMemoryPublicFeedbackThrottle(new SteppingClock(), perToken: 1, perClient: 1, perInstance: 1, Hour);

        var taken = throttle.TryAcquire("link", "client");
        Assert.True(taken.Allowed);
        Assert.NotNull(taken.AcquiredAtUtc);
        Assert.False(throttle.TryAcquire("link", "client").Allowed);

        throttle.Release("link", "client", taken);

        Assert.True(throttle.TryAcquire("link", "client").Allowed);
    }

    [Fact]
    public void Releasing_a_refused_decision_or_a_slot_that_already_left_the_window_changes_nothing()
    {
        var clock = new SteppingClock();
        var throttle = new InMemoryPublicFeedbackThrottle(clock, perToken: 1, perClient: 100, perInstance: 100, Hour);

        var first = throttle.TryAcquire("link", "client");
        var refused = throttle.TryAcquire("link", "client");
        throttle.Release("link", "client", refused);
        Assert.False(throttle.TryAcquire("link", "client").Allowed);

        clock.Advance(Hour);
        var second = throttle.TryAcquire("link", "client");
        Assert.True(second.Allowed);
        // The first slot left the window an hour ago: releasing it must not free the second one.
        throttle.Release("link", "client", first);
        Assert.False(throttle.TryAcquire("link", "client").Allowed);
    }

    [Fact]
    public void The_retry_after_is_never_less_than_one_second()
    {
        var clock = new SteppingClock();
        var throttle = new InMemoryPublicFeedbackThrottle(clock, perToken: 1, perClient: 100, perInstance: 100, Hour);
        throttle.TryAcquire("link", "client");
        clock.Advance(Hour - TimeSpan.FromMilliseconds(1));

        Assert.Equal(TimeSpan.FromSeconds(1), throttle.TryAcquire("link", "client").RetryAfter);
    }

    private sealed class SteppingClock : IClock
    {
        public DateTime UtcNow { get; private set; } = new(2026, 12, 17, 1, 0, 0, DateTimeKind.Utc);

        public void Advance(TimeSpan by) => UtcNow += by;
    }
}
