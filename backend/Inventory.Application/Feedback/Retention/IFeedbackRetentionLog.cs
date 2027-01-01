namespace Inventory.Application.Feedback.Retention;

/// <summary>
/// The reply-email erasure's log sink, behind a port so the Application layer names what happened
/// rather than how it is written down (issue #1434) - the shape <c>INayaxSalesReconciliationLog</c>
/// has.
///
/// <para><strong>Counts and business ids only, and that is structural.</strong> There is no method
/// here with a parameter that could carry a reply address, a message, a product name, a selection
/// code, a machine or a feedback id, so none of them can reach a sink by anybody forgetting to
/// withhold it. A log line is the one artefact of this run that leaves the business's own boundary,
/// and the whole purpose of the run is to stop holding an address - writing it into a log on the way
/// out would defeat it exactly.</para>
/// </summary>
public interface IFeedbackRetentionLog
{
    /// <summary>The runner started, before its first delay.</summary>
    void RetentionStarted();

    /// <summary>The runner's loop ended, which only cancellation does.</summary>
    void RetentionStopped();

    /// <summary>One sweep is about to run, over this many businesses.</summary>
    void SweepStarted(int businesses);

    /// <summary>
    /// One sweep finished: how many businesses it covered and how many reply addresses it erased
    /// across all of them.
    /// </summary>
    void SweepCompleted(int businesses, int erased);

    /// <summary>
    /// What one business's erasure did: its key, how many addresses it erased and in how many bounded
    /// steps. Emitted only when there was something to erase, so a quiet day is one sweep line rather
    /// than a line per business.
    /// </summary>
    void BusinessErased(int businessId, FeedbackReplyEmailErasure erasure);

    /// <summary>
    /// One business's erasure ended on a failure. Its key and the failure's <em>type name</em> only:
    /// an exception message can quote what it was given. The other businesses continue and the next
    /// sweep is this one's retry.
    /// </summary>
    void BusinessFailed(int businessId, string failureType);

    /// <summary>
    /// Reading which businesses there are failed, so this sweep ran for nobody and erased nothing.
    /// The next day is the retry.
    /// </summary>
    void BusinessListFailed(string failureType);
}
