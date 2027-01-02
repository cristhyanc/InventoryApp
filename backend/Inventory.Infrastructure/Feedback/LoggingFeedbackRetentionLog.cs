using Inventory.Application.Feedback.Retention;
using Inventory.Domain.Feedback;
using Microsoft.Extensions.Logging;

namespace Inventory.Infrastructure.Feedback;

/// <summary>
/// <see cref="IFeedbackRetentionLog"/> over <c>ILogger</c> (issue #1434) - the arrangement
/// <c>LoggingNayaxSalesReconciliationLog</c> has: the Application layer declares the fixed set of
/// events, and this is the one place they become log lines.
///
/// <para><strong>What cannot be logged is not a parameter anywhere above.</strong> No overload here
/// accepts a reply address, a message, a product name, a selection code, a machine or a feedback id,
/// so none of them can reach a sink by anybody forgetting to withhold it. What a business's line
/// carries is its own key and two counts - which is exactly what the issue asks for, and the only
/// thing it could carry without undoing the erasure it is reporting.</para>
///
/// <para>Structured names rather than interpolation, so the fields are queryable in Azure Monitor and
/// so no formatted string can be assembled from something wider than the parameter list.</para>
/// </summary>
public sealed class LoggingFeedbackRetentionLog : IFeedbackRetentionLog
{
    private readonly ILogger<LoggingFeedbackRetentionLog> _logger;

    public LoggingFeedbackRetentionLog(ILogger<LoggingFeedbackRetentionLog> logger)
    {
        _logger = logger;
    }

    /// <inheritdoc />
    public void RetentionStarted() =>
        _logger.LogInformation(
            "The customer feedback reply-email erasure has started; the first sweep runs in "
                + "{FirstSweepMinutes} minutes, then every {SweepIntervalHours} hours, erasing every "
                + "reply address {RetentionDays} days or more past its item being resolved.",
            (int)FeedbackReplyEmailRetentionRunner.FirstSweepDelay.TotalMinutes,
            (int)FeedbackReplyEmailRetentionRunner.SweepInterval.TotalHours,
            (int)CustomerFeedbackRetentionPolicy.ReplyEmailRetention.TotalDays);

    /// <inheritdoc />
    public void RetentionStopped() =>
        _logger.LogInformation("The customer feedback reply-email erasure has stopped.");

    /// <inheritdoc />
    public void SweepStarted(int businesses) =>
        _logger.LogInformation(
            "Erasing due customer feedback reply emails for {Businesses} businesses.", businesses);

    /// <inheritdoc />
    public void SweepCompleted(int businesses, int erased) =>
        _logger.LogInformation(
            "Erased {Erased} customer feedback reply emails across {Businesses} businesses.",
            erased,
            businesses);

    /// <inheritdoc />
    public void BusinessErased(int businessId, FeedbackReplyEmailErasure erasure)
    {
        ArgumentNullException.ThrowIfNull(erasure);

        _logger.LogInformation(
            "Erased {Erased} customer feedback reply emails for business {BusinessId} in "
                + "{Batches} step(s).",
            erasure.Erased,
            businessId,
            erasure.Batches);
    }

    /// <inheritdoc />
    public void BusinessFailed(int businessId, string failureType) =>
        _logger.LogWarning(
            "Erasing due customer feedback reply emails for business {BusinessId} ended on "
                + "{FailureType}; the other businesses continue and the next sweep retries this one.",
            businessId,
            failureType);

    /// <inheritdoc />
    public void BusinessListFailed(string failureType) =>
        _logger.LogWarning(
            "Reading which businesses to erase customer feedback reply emails for failed with "
                + "{FailureType}; this sweep erased nothing and the next one is the retry.",
            failureType);
}
