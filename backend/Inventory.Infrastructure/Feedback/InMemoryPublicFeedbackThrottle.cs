using Inventory.Application.Feedback.Public;
using Inventory.Application.Time;
using Inventory.Domain.Feedback;

namespace Inventory.Infrastructure.Feedback;

/// <summary>
/// The abuse limits of the anonymous feedback submission route (issue #1425), kept in memory: per
/// link token (keyed by its hash, never the token), per client address, and one ceiling for the
/// whole instance, each a rolling window of <see cref="CustomerFeedbackPolicy.ThrottleWindow"/>.
///
/// <para><strong>Single instance, by design.</strong> The counters live in this process and are not
/// rows, so a restart forgets them and a second App Service instance would count separately. The API
/// runs as one instance today; scaling out multiplies every limit by the instance count until a
/// shared store replaces this one (docs/architecture.md § Public customer feedback endpoints).</para>
///
/// <para>A submission is counted against all three windows only when all three allow it, so a
/// refused attempt consumes nothing, and <see cref="Release"/> gives the slot back when the
/// submission turns out to be a retry of one already stored. A refusal carries the time until the earliest exceeded window
/// frees a slot, which the route returns as <c>Retry-After</c>. Keys whose windows are empty are
/// dropped as the clock passes them, so memory is bounded by the submissions of the last hour.</para>
/// </summary>
public sealed class InMemoryPublicFeedbackThrottle : IPublicFeedbackThrottle
{
    private const string GlobalKey = "*";

    /// <summary>How many calls pass between sweeps of keys whose windows have emptied.</summary>
    private const int SweepEvery = 256;

    private readonly IClock _clock;
    private readonly int _perToken;
    private readonly int _perClient;
    private readonly int _perInstance;
    private readonly TimeSpan _window;
    private readonly Lock _gate = new();
    private readonly Dictionary<string, LinkedList<DateTime>> _tokens = new(StringComparer.Ordinal);
    private readonly Dictionary<string, LinkedList<DateTime>> _clients = new(StringComparer.Ordinal);
    private readonly Dictionary<string, LinkedList<DateTime>> _instance = new(StringComparer.Ordinal);
    private int _callsSinceSweep;

    public InMemoryPublicFeedbackThrottle(IClock clock)
        : this(
            clock,
            CustomerFeedbackPolicy.SubmissionsPerTokenPerHour,
            CustomerFeedbackPolicy.SubmissionsPerClientPerHour,
            CustomerFeedbackPolicy.SubmissionsPerInstancePerHour,
            CustomerFeedbackPolicy.ThrottleWindow)
    {
    }

    /// <summary>For tests that need a smaller ceiling than the published one.</summary>
    public InMemoryPublicFeedbackThrottle(IClock clock, int perToken, int perClient, int perInstance, TimeSpan window)
    {
        ArgumentNullException.ThrowIfNull(clock);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(perToken, 0);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(perClient, 0);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(perInstance, 0);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(window, TimeSpan.Zero);

        _clock = clock;
        _perToken = perToken;
        _perClient = perClient;
        _perInstance = perInstance;
        _window = window;
    }

    /// <inheritdoc />
    public PublicFeedbackThrottleDecision TryAcquire(string tokenHash, string clientAddressKey)
    {
        ArgumentException.ThrowIfNullOrEmpty(tokenHash);
        ArgumentException.ThrowIfNullOrEmpty(clientAddressKey);

        var now = _clock.UtcNow;

        lock (_gate)
        {
            SweepIfDue(now);

            var token = Window(_tokens, tokenHash, now);
            var client = Window(_clients, clientAddressKey, now);
            var instance = Window(_instance, GlobalKey, now);

            var retryAfter = TimeSpan.Zero;
            retryAfter = Max(retryAfter, Exceeded(token, _perToken, now));
            retryAfter = Max(retryAfter, Exceeded(client, _perClient, now));
            retryAfter = Max(retryAfter, Exceeded(instance, _perInstance, now));

            if (retryAfter > TimeSpan.Zero)
            {
                return new PublicFeedbackThrottleDecision(false, retryAfter);
            }

            token.AddLast(now);
            client.AddLast(now);
            instance.AddLast(now);
            return new PublicFeedbackThrottleDecision(true, TimeSpan.Zero, now);
        }
    }

    /// <inheritdoc />
    public void Release(string tokenHash, string clientAddressKey, PublicFeedbackThrottleDecision decision)
    {
        ArgumentException.ThrowIfNullOrEmpty(tokenHash);
        ArgumentException.ThrowIfNullOrEmpty(clientAddressKey);
        ArgumentNullException.ThrowIfNull(decision);

        if (!decision.Allowed || decision.AcquiredAtUtc is not { } acquiredAt)
        {
            return;
        }

        lock (_gate)
        {
            RemoveOne(_tokens, tokenHash, acquiredAt);
            RemoveOne(_clients, clientAddressKey, acquiredAt);
            RemoveOne(_instance, GlobalKey, acquiredAt);
        }
    }

    /// <summary>
    /// Removes one entry recorded at <paramref name="acquiredAt"/>, searching from the newest end
    /// (a release follows its acquisition within one request). Entries recorded at the same instant
    /// are interchangeable, so which of them goes does not matter.
    /// </summary>
    private static void RemoveOne(Dictionary<string, LinkedList<DateTime>> windows, string key, DateTime acquiredAt)
    {
        if (windows.TryGetValue(key, out var window) && window.FindLast(acquiredAt) is { } entry)
        {
            window.Remove(entry);
        }
    }

    private LinkedList<DateTime> Window(Dictionary<string, LinkedList<DateTime>> windows, string key, DateTime now)
    {
        if (!windows.TryGetValue(key, out var window))
        {
            window = new LinkedList<DateTime>();
            windows.Add(key, window);
        }

        Prune(window, now);
        return window;
    }

    /// <summary>Zero while the window has room; otherwise the time until its oldest entry leaves it (at least one second).</summary>
    private TimeSpan Exceeded(LinkedList<DateTime> window, int limit, DateTime now)
    {
        if (window.Count < limit)
        {
            return TimeSpan.Zero;
        }

        var wait = window.First!.Value + _window - now;
        return wait < TimeSpan.FromSeconds(1) ? TimeSpan.FromSeconds(1) : wait;
    }

    private void Prune(LinkedList<DateTime> window, DateTime now)
    {
        while (window.First is { } oldest && oldest.Value + _window <= now)
        {
            window.RemoveFirst();
        }
    }

    private void SweepIfDue(DateTime now)
    {
        if (++_callsSinceSweep < SweepEvery)
        {
            return;
        }

        _callsSinceSweep = 0;
        Sweep(_tokens, now);
        Sweep(_clients, now);
    }

    private void Sweep(Dictionary<string, LinkedList<DateTime>> windows, DateTime now)
    {
        foreach (var key in windows.Keys.ToList())
        {
            var window = windows[key];
            Prune(window, now);
            if (window.Count == 0)
            {
                windows.Remove(key);
            }
        }
    }

    private static TimeSpan Max(TimeSpan left, TimeSpan right) => left > right ? left : right;
}
