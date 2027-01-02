namespace Inventory.Application.Feedback.Retention;

/// <summary>
/// The one persistence port of decision D6's reply-email erasure (issue #1434): erase the reply
/// addresses of the current business's Resolved feedback that is 90 days or more past resolving.
///
/// <para><strong>It is an ordinary tenant-owned write.</strong> The adapter runs in a service scope
/// resolved to one business, so the central query filters narrow what it reads and
/// <c>BusinessOwnershipEnforcer</c> checks what it writes, with <strong>no
/// <c>IgnoreQueryFilters</c> read, no write lease and no business predicate of its own</strong> - the
/// one reviewed filter-ignoring link read and the one denied-scope write window of the anonymous
/// routes (issue #1425) belong to <c>EfPublicFeedbackStore</c> and are not reached from here.</para>
///
/// <para><strong>One method, no filter the caller can widen.</strong> It takes the cutoff instant
/// <c>CustomerFeedbackRetentionPolicy.ReplyEmailCutoffUtc</c> computed and a row bound, and nothing
/// else: no business id, no predicate, no column list, no status and no page, so there is no way to
/// erase anything other than what the rule says is due.</para>
/// </summary>
public interface IFeedbackReplyEmailRetentionStore
{
    /// <summary>
    /// Erases the reply address of at most <paramref name="maxRows"/> of this business's feedback
    /// items that are Resolved, were resolved at or before <paramref name="cutoffUtc"/> and still
    /// carry one, and answers how many it erased.
    ///
    /// <para>Fewer than <paramref name="maxRows"/> means there was nothing more due, which is what
    /// lets the use case stop. Zero is the ordinary answer for a business with nothing due and for
    /// every run after the first - erasing is idempotent because an item with no address is not
    /// due.</para>
    /// </summary>
    Task<int> EraseRepliesResolvedOnOrBeforeAsync(
        DateTime cutoffUtc, int maxRows, CancellationToken cancellationToken);
}
