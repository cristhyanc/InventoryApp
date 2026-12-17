using Inventory.Application.Feedback.Public;
using Inventory.Application.Time;
using Inventory.Domain.Feedback;
using Inventory.Infrastructure.Feedback;
using Xunit;

namespace InventoryApi.Tests.Adapters;

/// <summary>
/// The in-memory record of accepted public feedback submissions (issue #1425): a pair is found only
/// for its own token hash and request id, only within the replay window, and the memory never holds
/// more than its capacity.
/// </summary>
public class InMemoryPublicFeedbackReplayMemoryTests
{
    private static readonly PublicFeedbackAcceptedSubmission Accepted = new(4, 9);

    [Fact]
    public void A_pair_is_found_only_for_its_own_token_and_request_id()
    {
        var memory = new InMemoryPublicFeedbackReplayMemory(new SteppingClock());
        var requestId = Guid.NewGuid();

        memory.Remember("link-a", requestId, Accepted);

        Assert.Equal(Accepted, memory.Find("link-a", requestId));
        Assert.Null(memory.Find("link-b", requestId));
        Assert.Null(memory.Find("link-a", Guid.NewGuid()));
    }

    [Fact]
    public void A_pair_is_forgotten_when_its_window_ends_and_remembering_again_does_not_extend_it()
    {
        var clock = new SteppingClock();
        var memory = new InMemoryPublicFeedbackReplayMemory(clock);
        var requestId = Guid.NewGuid();

        memory.Remember("link", requestId, Accepted);
        clock.Advance(CustomerFeedbackPolicy.ReplayWindow - TimeSpan.FromMinutes(1));
        memory.Remember("link", requestId, Accepted);
        Assert.NotNull(memory.Find("link", requestId));

        clock.Advance(TimeSpan.FromMinutes(1));

        Assert.Null(memory.Find("link", requestId));
        Assert.Equal(0, memory.Count);
    }

    [Fact]
    public void The_memory_never_holds_more_than_its_capacity_and_drops_the_oldest_first()
    {
        var memory = new InMemoryPublicFeedbackReplayMemory(new SteppingClock(), TimeSpan.FromHours(24), capacity: 3);
        var ids = Enumerable.Range(0, 5).Select(_ => Guid.NewGuid()).ToList();

        foreach (var id in ids)
            memory.Remember("link", id, Accepted);

        Assert.Equal(3, memory.Count);
        Assert.Null(memory.Find("link", ids[0]));
        Assert.Null(memory.Find("link", ids[1]));
        Assert.NotNull(memory.Find("link", ids[4]));
    }

    [Fact]
    public void The_published_capacity_covers_every_row_the_instance_ceiling_admits_in_one_window()
    {
        Assert.Equal(
            CustomerFeedbackPolicy.SubmissionsPerInstancePerHour * 24,
            CustomerFeedbackPolicy.ReplayMemoryCapacity);
        Assert.Equal(TimeSpan.FromHours(24), CustomerFeedbackPolicy.ReplayWindow);
    }

    private sealed class SteppingClock : IClock
    {
        public DateTime UtcNow { get; private set; } = new(2026, 12, 18, 0, 0, 0, DateTimeKind.Utc);

        public void Advance(TimeSpan by) => UtcNow += by;
    }
}
