using Inventory.Application.Time;
using Inventory.Domain.Feedback;

namespace Inventory.Application.Feedback.Retention;

/// <summary>
/// What one business's erasure did (issue #1434): how many reply addresses were erased and how many
/// bounded steps it took. Both are counts; neither says anything about which items they were.
/// </summary>
/// <param name="Erased">How many reply addresses this run set to <see langword="null"/>.</param>
/// <param name="Batches">
/// How many erasing steps it took. One is the ordinary answer - a business with a backlog longer than
/// <see cref="CustomerFeedbackRetentionPolicy.EraseBatchRows"/> takes more, and an operator reading
/// the log can see that it did.
/// </param>
public sealed record FeedbackReplyEmailErasure(int Erased, int Batches);

/// <summary>
/// Decision D6's reply-email erasure for one business (issue #1434, fourth child of #1424): every
/// feedback item of the current business that is Resolved and was resolved 90 days or more ago has
/// its reply address set to <see langword="null"/>, and nothing else about it is touched.
///
/// <para><strong>It is an ordinary tenant-owned write, in the caller's own resolved scope.</strong>
/// The host opens one service scope per business and publishes that business into it
/// (<c>IFeedbackRetentionScopes</c>), so from here down this is the same boundary a member's request
/// runs inside: the central query filters decide what is readable and
/// <c>BusinessOwnershipEnforcer</c> decides what may be written, with no lease, no
/// <c>IgnoreQueryFilters</c> read and no business predicate anywhere on the path. That is the whole
/// of the tenancy design, and it is why this issue adds none of the three.</para>
///
/// <para><strong>The rule is the domain's, and the clock is the port's.</strong>
/// <see cref="CustomerFeedbackRetentionPolicy"/> converts the instant into the cutoff to compare
/// against and says how big a step may be; this use case only asks <see cref="IClock"/> what time it
/// is and repeats the step until there is nothing more due. Reading the clock once per business and
/// not once per step is deliberate: a long backlog must be erased against one cutoff, or the last
/// step would be working from a later one than the first.</para>
///
/// <para><strong>It is idempotent.</strong> An item with no address is not due, so a second run - the
/// next day's, or one after a restart - erases nothing and writes nothing. That is also what makes it
/// safely restartable: each step commits on its own, so an interrupted run leaves the addresses it
/// had already erased erased and the rest to the next run.</para>
/// </summary>
public sealed class EraseResolvedFeedbackReplyEmails
{
    private readonly IFeedbackReplyEmailRetentionStore _store;
    private readonly IClock _clock;

    public EraseResolvedFeedbackReplyEmails(IFeedbackReplyEmailRetentionStore store, IClock clock)
    {
        _store = store;
        _clock = clock;
    }

    /// <summary>Erases everything due for the current business.</summary>
    public async Task<FeedbackReplyEmailErasure> Handle(CancellationToken cancellationToken)
    {
        var cutoffUtc = CustomerFeedbackRetentionPolicy.ReplyEmailCutoffUtc(_clock.UtcNow);

        var erased = 0;
        var batches = 0;

        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var step = await _store
                .EraseRepliesResolvedOnOrBeforeAsync(
                    cutoffUtc, CustomerFeedbackRetentionPolicy.EraseBatchRows, cancellationToken)
                .ConfigureAwait(false);

            erased += step;
            batches++;

            // A step that did not fill its bound found everything that was left, so there is nothing
            // to come back for. A full step is asked again, because a full step is the one answer
            // that cannot tell "exactly this many were due" from "more are waiting".
            if (step < CustomerFeedbackRetentionPolicy.EraseBatchRows) return new FeedbackReplyEmailErasure(erased, batches);
        }
    }
}
