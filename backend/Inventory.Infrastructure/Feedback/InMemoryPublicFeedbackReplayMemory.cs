using Inventory.Application.Feedback.Public;
using Inventory.Application.Time;
using Inventory.Domain.Feedback;

namespace Inventory.Infrastructure.Feedback;

/// <summary>
/// The in-memory record of accepted public feedback submissions (issue #1425), so a retry can be
/// answered with its original <c>202</c> while the throttle's limits are spent without the request
/// reaching the database.
///
/// <para><strong>What it holds.</strong> One entry per (token hash, request id) pair this process
/// stored, or recognised through the unique index as a retry of a stored row, in the last
/// <see cref="CustomerFeedbackPolicy.ReplayWindow"/>: the pair and the link and business ids the
/// store reported, for the audit event. Never the token, never any feedback content. It is filled
/// only from the store's own answers, so it reads nothing the store did not just write or
/// confirm.</para>
///
/// <para><strong>Bounded.</strong> Entries leave after the window, and at most
/// <see cref="CustomerFeedbackPolicy.ReplayMemoryCapacity"/> are kept (oldest out first). Every
/// entry needed a free throttle slot to be recorded, so the memory cannot grow faster than the
/// limits admit.</para>
///
/// <para><strong>Single instance, like the throttle.</strong> A restart forgets it; see
/// docs/architecture.md § Public customer feedback endpoints for what that means for a retry.</para>
/// </summary>
public sealed class InMemoryPublicFeedbackReplayMemory : IPublicFeedbackReplayMemory
{
    private readonly IClock _clock;
    private readonly TimeSpan _window;
    private readonly int _capacity;
    private readonly Lock _gate = new();
    private readonly Dictionary<(string TokenHash, Guid RequestId), PublicFeedbackAcceptedSubmission> _entries = new();
    private readonly Queue<(string TokenHash, Guid RequestId, DateTime RememberedAtUtc)> _order = new();

    public InMemoryPublicFeedbackReplayMemory(IClock clock)
        : this(clock, CustomerFeedbackPolicy.ReplayWindow, CustomerFeedbackPolicy.ReplayMemoryCapacity)
    {
    }

    /// <summary>For tests that need a smaller window or capacity than the published ones.</summary>
    public InMemoryPublicFeedbackReplayMemory(IClock clock, TimeSpan window, int capacity)
    {
        ArgumentNullException.ThrowIfNull(clock);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(window, TimeSpan.Zero);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(capacity, 0);

        _clock = clock;
        _window = window;
        _capacity = capacity;
    }

    /// <summary>How many pairs are held now, for tests of the bound.</summary>
    public int Count
    {
        get
        {
            lock (_gate)
            {
                Prune(_clock.UtcNow);
                return _entries.Count;
            }
        }
    }

    /// <inheritdoc />
    public PublicFeedbackAcceptedSubmission? Find(string tokenHash, Guid clientRequestId)
    {
        ArgumentException.ThrowIfNullOrEmpty(tokenHash);

        lock (_gate)
        {
            Prune(_clock.UtcNow);
            return _entries.GetValueOrDefault((tokenHash, clientRequestId));
        }
    }

    /// <inheritdoc />
    public void Remember(string tokenHash, Guid clientRequestId, PublicFeedbackAcceptedSubmission submission)
    {
        ArgumentException.ThrowIfNullOrEmpty(tokenHash);
        ArgumentNullException.ThrowIfNull(submission);

        var now = _clock.UtcNow;

        lock (_gate)
        {
            Prune(now);

            // Already held: its window runs from when it was first accepted, which is the promise.
            if (!_entries.TryAdd((tokenHash, clientRequestId), submission))
            {
                return;
            }

            _order.Enqueue((tokenHash, clientRequestId, now));
            while (_entries.Count > _capacity && _order.TryDequeue(out var oldest))
            {
                _entries.Remove((oldest.TokenHash, oldest.RequestId));
            }
        }
    }

    private void Prune(DateTime now)
    {
        while (_order.TryPeek(out var oldest) && oldest.RememberedAtUtc + _window <= now)
        {
            _order.Dequeue();
            _entries.Remove((oldest.TokenHash, oldest.RequestId));
        }
    }
}
