using Inventory.Application.Feedback.Retention;

namespace InventoryApi.Adapters.FeedbackRetention;

/// <summary>
/// The host-side half of decision D6's reply-email erasure (issue #1434): the sixth hosted background
/// service this application runs, beside <c>Auth/MemberProfileRefreshWorker</c> (issue #524),
/// <c>Adapters/NayaxSqs/NayaxSqsSalesReaderWorker</c> (issue #1103),
/// <c>Adapters/NayaxReconciliation/NayaxSalesReconciliationWorker</c> (issue #1104),
/// <c>Adapters/ReimbursementImport/ReimbursementImportJobWorker</c> (issue #1149) and
/// <c>Adapters/SalesHistoryImport/NayaxSalesHistoryImportJobWorker</c> (issue #1304).
///
/// <para><strong>It is hosting glue and holds no rule.</strong> Everything it does is call
/// <see cref="FeedbackReplyEmailRetentionRunner.RunAsync"/> with the host's stopping token. When to
/// sweep, which businesses there are, what is due and what erasing means are all decided in
/// <c>Inventory.Application</c> and <c>Inventory.Domain</c>; the reason this class exists at all is
/// that <c>BackgroundService</c> is a hosting type and a loop started by the host is a hosting
/// concern.</para>
///
/// <para><strong>It is in-process, and that is the current decision rather than an oversight.</strong>
/// docs/architecture.md § Azure Functions and background workloads is explicit about scheduled work:
/// put the rule in <c>Inventory.Application</c> behind narrow ports and invoke it from the thinnest
/// possible adapter. The production store is one SQLite file with one writer on the App Service's own
/// mount, so a second host writing it is outside the supported envelope; running here keeps one writer
/// and needs no second identity, configuration surface or telemetry source. It needs no credential of
/// any kind - it reads and clears one column of the business's own rows and calls nothing external.
/// App Service <strong>Always On</strong> is what keeps the process alive to sweep, and is the same
/// human prerequisite the workers above have.</para>
///
/// <para><strong>Nothing it does can stop the host.</strong> The runner turns every per-business
/// failure into a logged line and returns on cancellation; this class adds no <c>catch</c> of its own
/// because there is nothing left for one to do.</para>
/// </summary>
public sealed class FeedbackReplyEmailRetentionWorker : BackgroundService
{
    private readonly FeedbackReplyEmailRetentionRunner _runner;

    public FeedbackReplyEmailRetentionWorker(FeedbackReplyEmailRetentionRunner runner)
    {
        _runner = runner;
    }

    /// <inheritdoc />
    protected override Task ExecuteAsync(CancellationToken stoppingToken) =>
        _runner.RunAsync(stoppingToken);
}
