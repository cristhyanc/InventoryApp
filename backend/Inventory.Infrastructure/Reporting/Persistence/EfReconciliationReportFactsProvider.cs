using Inventory.Application.Reporting.Reconciliation;
using Inventory.Application.Time;
using Inventory.Domain.FinancialConfiguration;
using Inventory.Domain.NayaxSqs;
using Inventory.Infrastructure.Data;
using Inventory.Infrastructure.Models;
using Microsoft.EntityFrameworkCore;

namespace Inventory.Infrastructure.Reporting.Persistence;

/// <summary>
/// The EF Core implementation of <see cref="IReconciliationReportFactsProvider"/>. It lives in
/// Inventory.Infrastructure for the same reason as
/// <see cref="EfBookkeepingReportFactsProvider"/>/<see cref="EfDailyReportFactsProvider"/>: it
/// depends on <see cref="AppDbContext"/>, which moved here in issue #307 ahead of this adapter
/// family (issue #308, Persistence 7/8 of #153).
///
/// Its completed-sale and all-status sales queries are shared with
/// <see cref="EfBookkeepingReportFactsProvider"/>/<see cref="EfDailyReportFactsProvider"/> through
/// <see cref="EfReportingSharedQueries"/>, as is the wholly-inside date rule that decides which
/// payouts a requested range may count at all
/// (<see cref="EfReportingSharedQueries.IsPeriodWhollyInside"/>, shared with bookkeeping's
/// settlement query since issue #1253). Its per-reimbursement-period facts, with the
/// <c>Devices</c>/<c>DevicePayments</c>/<c>PaymentMethods</c>/<c>Fees</c> navigation graph and the
/// card-gross fallback cascade between them, are specific to reconciliation and have no bookkeeping
/// or daily equivalent, so they stay local to this adapter.
/// </summary>
public sealed class EfReconciliationReportFactsProvider : IReconciliationReportFactsProvider
{
    private readonly AppDbContext _db;
    private readonly IBusinessCalendar _businessCalendar;

    public EfReconciliationReportFactsProvider(AppDbContext db, IBusinessCalendar businessCalendar)
    {
        _db = db;
        _businessCalendar = businessCalendar;
    }

    public async Task<ReconciliationReportFacts> GetFactsAsync(DateTime from, DateTime to, long? machineId, CancellationToken cancellationToken)
    {
        // Sales are selected and attributed by business date (issue #1250): between the
        // business-day midnights the requested dates cover, and - inside the loop below - on the
        // business date of each sale's own instant. A reimbursement's own coverage dates are
        // date-only values and keep their plain calendar-date comparison.
        var window = EfReportingSharedQueries.SalesWindow(_businessCalendar, from, to);
        var endExclusive = to.Date.AddDays(1);
        var isMachineFiltered = machineId.HasValue;

        var paymentSummary = await PaymentSummaryAsync(window, machineId, cancellationToken);
        var sales = await EfReportingSharedQueries.SalesQuery(_db, window, machineId).ToListAsync(cancellationToken);
        var statusSales = await EfReportingSharedQueries.AllSalesQuery(_db, window, machineId).ToListAsync(cancellationToken);
        var reimbursements = await _db.ImportedReimbursements.AsNoTracking()
            .Where(x => x.ReimbursementStartDate.HasValue && x.ReimbursementEndDate.HasValue)
            .Include(x => x.Devices)
            .Include(x => x.DevicePayments)
            .Include(x => x.PaymentMethods)
            .Include(x => x.Fees)
            .ToListAsync(cancellationToken);

        // Reconciliation is deliberately period based: an overlapping reimbursement is not
        // silently attributed to a different requested period. Which payouts a range may count is
        // decided by the one shared predicate bookkeeping's settlement query also calls (issue
        // #1253), so the two reports cannot drift apart on the boundary convention.
        var matching = reimbursements
            .Where(x => EfReportingSharedQueries.IsPeriodWhollyInside(
                x.ReimbursementStartDate, x.ReimbursementEndDate, from, endExclusive))
            .OrderBy(x => x.Id)
            .ToList();

        var periods = new List<ReconciliationPeriodFacts>();
        foreach (var reimbursement in matching)
        {
            var periodFrom = reimbursement.ReimbursementStartDate!.Value.Date;
            var periodTo = reimbursement.ReimbursementEndDate!.Value.Date;
            // A reimbursement period's dates are date-only values, and the sale belongs to the
            // period that covers its *business* date (issue #1250) - not the UTC date of its
            // instant, which for the first 10-11 hours of a Sydney day is the previous one.
            var periodSales = sales.Where(x => IsInPeriod(x, periodFrom, periodTo)).ToList();
            // Issue #477: each period's own non-completed transactions, so a period-level
            // data-quality flag describes that period instead of repeating the whole range's counts.
            var periodStatusSales = statusSales.Where(x => IsInPeriod(x, periodFrom, periodTo)).ToList();
            periods.Add(BuildPeriodFacts(reimbursement, periodSales, periodStatusSales, machineId));
        }
        if (periods.Count == 0)
            periods.Add(BuildPeriodFacts(null, sales, statusSales, machineId, from, to));

        // The card sales outside every matched period (issue #1262), split by why: a sale whose
        // business date no imported reimbursement covers at all has not been reimbursed yet, and
        // one covered only by a payout that extends past the range belongs to a payout this range
        // cuts. Neither is compared with anything, so neither may become a difference.
        var outsideMatched = sales
            .Where(x => PaymentMethodClassifier.Classify(x.PaymentMethod) == NayaxPaymentType.Card &&
                !matching.Any(r => IsInPeriod(x, r.ReimbursementStartDate!.Value.Date, r.ReimbursementEndDate!.Value.Date)))
            .ToList();
        var partlyCoveredPayoutCardSales = outsideMatched
            .Where(x => reimbursements.Any(r => IsInPeriod(x, r.ReimbursementStartDate!.Value.Date, r.ReimbursementEndDate!.Value.Date)))
            .Sum(x => x.SettlementValue);
        var notYetReimbursedCardSales = outsideMatched.Sum(x => x.SettlementValue) - partlyCoveredPayoutCardSales;

        var coverage = await EfReportingSharedQueries.CoverageFactsAsync(
            _db, window, statusSales.Count > 0,
            // Any imported reimbursement *overlapping* the range, not only one this report could
            // match entirely inside it (issue #731). A settlement that straddles the boundary is
            // still settlement data for these dates, so the fee figures are unverified rather than
            // missing - the two answers mean different things.
            reimbursements.Any(x => x.ReimbursementStartDate!.Value.Date < endExclusive &&
                x.ReimbursementEndDate!.Value.Date >= from.Date),
            cancellationToken);

        return new ReconciliationReportFacts(
            periods,
            HasMatchedReimbursement: matching.Count != 0,
            TotalVendingSales: paymentSummary.GrossSales,
            CardSales: paymentSummary.CardSales,
            CashSales: paymentSummary.CashSales,
            TotalTransactionCount: sales.Count,
            CardTransactionCount: paymentSummary.CardTransactions,
            CashTransactionCount: paymentSummary.CashTransactions,
            UnknownPaymentTransactionCount: paymentSummary.UnknownTransactions,
            PendingTransactionCount: CountStatus(statusSales, NayaxTransactionStatus.Pending),
            RefundedTransactionCount: CountStatus(statusSales, NayaxTransactionStatus.Refunded),
            DeclinedOrCancelledTransactionCount: CountStatus(statusSales, NayaxTransactionStatus.CancelledOrDeclined),
            UnknownStatusTransactionCount: CountUnrecognisedStatus(statusSales),
            NullStatusTransactionCount: CountMissingStatus(statusSales),
            IsMachineFiltered: isMachineFiltered)
        {
            Coverage = coverage,
            NotYetReimbursedCardSales = notYetReimbursedCardSales,
            PartlyCoveredPayoutCardSales = partlyCoveredPayoutCardSales,
            ExcludedByReviewTransactionCount = statusSales.Count(x =>
                NayaxSaleCountingPolicy.Classify(x.TransactionStatusId, x.SqsVerification) == NayaxTransactionStatus.ExcludedByReview),
        };
    }

    /// <summary>
    /// Whether a sale falls in one imported reimbursement's coverage period, compared on the sale's
    /// business date against the period's date-only bounds (issue #1250).
    /// </summary>
    private bool IsInPeriod(NayaxSales sale, DateTime periodFrom, DateTime periodTo)
    {
        var businessDate = _businessCalendar.ToBusinessDate(sale.MachineAuthorizationTime).Date;
        return businessDate >= periodFrom && businessDate <= periodTo;
    }

    // The status counts are read before the completed-sale predicate removes those rows, which is
    // the only way the report can say what it excluded. They are reported, never summed into a
    // financial total: only status 12 is a completed sale.
    private static int CountStatus(IEnumerable<NayaxSales> rows, NayaxTransactionStatus status) =>
        rows.Count(x => NayaxTransactionStatusClassifier.Classify(x.TransactionStatusId) == status);

    private static int CountUnrecognisedStatus(IEnumerable<NayaxSales> rows) =>
        rows.Count(x => x.TransactionStatusId is not null &&
            NayaxTransactionStatusClassifier.Classify(x.TransactionStatusId) == NayaxTransactionStatus.Unknown);

    private static int CountMissingStatus(IEnumerable<NayaxSales> rows) =>
        rows.Count(x => x.TransactionStatusId is null);

    private static ReconciliationPeriodFacts BuildPeriodFacts(
        ImportedReimbursement? reimbursement, IReadOnlyList<NayaxSales> periodSales,
        IReadOnlyList<NayaxSales> periodStatusSales, long? machineId,
        DateTime? fallbackFrom = null, DateTime? fallbackTo = null)
    {
        var totalVendingSales = periodSales.Sum(x => x.SettlementValue);
        var cardSales = periodSales.Where(x => PaymentMethodClassifier.Classify(x.PaymentMethod) == NayaxPaymentType.Card)
            .Sum(x => x.SettlementValue);
        var cashSales = periodSales.Where(x => PaymentMethodClassifier.Classify(x.PaymentMethod) == NayaxPaymentType.Cash)
            .Sum(x => x.SettlementValue);
        var cardTransactionCount = periodSales.Count(x => PaymentMethodClassifier.Classify(x.PaymentMethod) == NayaxPaymentType.Card);
        var hasImported = reimbursement is not null;

        var devices = reimbursement?.Devices
            .Where(x => !machineId.HasValue || (long.TryParse(x.MachineNumber, out var parsed) && parsed == machineId.Value))
            .ToList() ?? new List<ImportedReimbursementDevice>();
        var paymentRows = devices.Count == 0
            ? (!machineId.HasValue ? reimbursement?.DevicePayments.ToList() ?? new List<ImportedDevicePayment>() : new List<ImportedDevicePayment>())
            : reimbursement!.DevicePayments.Where(x =>
                devices.Any(d => d.EntityId is not null && d.EntityId == x.EntityId) ||
                (devices.Count == 1 && devices[0].EntityId is null && x.EntityId is null)).ToList();
        var hasPaymentRows = paymentRows.Count != 0;
        var paymentMethodRows = !machineId.HasValue
            ? reimbursement?.PaymentMethods.Where(x => !x.IsPreviousPeriod).ToList() ?? new List<ImportedPaymentMethod>()
            : new List<ImportedPaymentMethod>();
        var hasAccountPaymentRows = paymentMethodRows.Count != 0;
        var reportedGross = hasPaymentRows
            ? paymentRows.Where(x => PaymentMethodClassifier.Classify(x.PaymentMethodDescription, x.RecognitionDescription) == NayaxPaymentType.Card)
                .Sum(x => x.TotalSum ?? 0m)
            : hasAccountPaymentRows
                ? paymentMethodRows.Where(x => PaymentMethodClassifier.Classify(x.PaymentMethodDescription, x.RecognitionDescription) == NayaxPaymentType.Card)
                    .Sum(x => x.TotalSalesSum ?? 0m)
            : devices.Count != 0
                ? devices.Sum(x => x.TotalBillableTransactionAmount ?? 0m)
                : machineId.HasValue ? 0m : reimbursement?.Total ?? 0m;
        var reportedCount = hasPaymentRows
            ? paymentRows.Where(x => PaymentMethodClassifier.Classify(x.PaymentMethodDescription, x.RecognitionDescription) == NayaxPaymentType.Card)
                .Sum(x => x.SalesCount ?? 1)
            : hasAccountPaymentRows
                ? paymentMethodRows.Where(x => PaymentMethodClassifier.Classify(x.PaymentMethodDescription, x.RecognitionDescription) == NayaxPaymentType.Card)
                    .Sum(x => x.TotalSalesCount ?? 1)
            : devices.Sum(x => x.TotalBillableTransactionCount ?? 0);

        var fees = reimbursement?.Fees.Where(x => !x.IsPreviousPeriod).ToList() ?? new List<ImportedFee>();
        var processingFees = fees.Where(IsProcessingFee).Sum(FeeExGst);
        var otherFees = fees.Where(x => !IsProcessingFee(x)).Sum(FeeExGst);
        var feeGst = fees.Sum(FeeGst);
        var actualNet = reimbursement?.Total ?? 0m;
        var paymentDetailMissing = hasImported && !hasPaymentRows && !hasAccountPaymentRows;
        var warning = machineId.HasValue || paymentDetailMissing ||
            periodSales.Any(x => PaymentMethodClassifier.Classify(x.PaymentMethod) == NayaxPaymentType.Unknown);
        var hasGstClassification = fees.Any(x => x.VatPercentage.HasValue);

        return new ReconciliationPeriodFacts(
            reimbursement?.ReimbursementStartDate?.Date ?? fallbackFrom!.Value.Date,
            reimbursement?.ReimbursementEndDate?.Date ?? fallbackTo!.Value.Date,
            reimbursement?.ReimbursementPayoutDate,
            hasImported,
            totalVendingSales, cardSales, cashSales, cardTransactionCount,
            periodSales.Count, periodSales.Count(x => PaymentMethodClassifier.Classify(x.PaymentMethod) == NayaxPaymentType.Cash),
            reportedGross, reportedCount,
            processingFees, feeGst, otherFees,
            hasGstClassification, warning, paymentDetailMissing, actualNet,
            CountStatus(periodStatusSales, NayaxTransactionStatus.Pending),
            CountStatus(periodStatusSales, NayaxTransactionStatus.Refunded),
            CountStatus(periodStatusSales, NayaxTransactionStatus.CancelledOrDeclined),
            CountUnrecognisedStatus(periodStatusSales),
            CountMissingStatus(periodStatusSales));
    }

    private static bool IsProcessingFee(ImportedFee fee) =>
        (fee.FeesTypeId ?? string.Empty).Contains("processing", StringComparison.OrdinalIgnoreCase) ||
        (fee.FeeTypeDescription ?? string.Empty).Contains("processing", StringComparison.OrdinalIgnoreCase);

    private static decimal FeeGst(ImportedFee fee)
    {
        if (fee.TotalSumWithVat.HasValue && fee.TotalSum.HasValue)
            return fee.TotalSumWithVat.Value - fee.TotalSum.Value;
        if (fee.TotalSumWithVat.HasValue && fee.VatPercentage.HasValue)
            return fee.TotalSumWithVat.Value * fee.VatPercentage.Value / (100m + fee.VatPercentage.Value);
        return 0m;
    }

    private static decimal FeeExGst(ImportedFee fee) =>
        fee.TotalSum ?? (fee.TotalSumWithVat.HasValue ? fee.TotalSumWithVat.Value - FeeGst(fee) : 0m);

    private async Task<SalesPaymentSummary> PaymentSummaryAsync(
        EfReportingSharedQueries.BusinessDateSalesWindow window, long? machineId, CancellationToken cancellationToken)
    {
        var rows = await EfReportingSharedQueries.SalesQuery(_db, window, machineId)
            .Select(x => new { x.PaymentMethod, x.SettlementValue })
            .ToListAsync(cancellationToken);
        var classified = rows.GroupBy(x => PaymentMethodClassifier.Classify(x.PaymentMethod))
            .ToDictionary(x => x.Key, x => new { Sales = x.Sum(y => y.SettlementValue), Count = x.Count() });
        var card = classified.GetValueOrDefault(NayaxPaymentType.Card);
        var cash = classified.GetValueOrDefault(NayaxPaymentType.Cash);
        var unknown = classified.GetValueOrDefault(NayaxPaymentType.Unknown);
        return new SalesPaymentSummary(
            rows.Sum(x => x.SettlementValue), rows.Count,
            card?.Sales ?? 0m, card?.Count ?? 0,
            cash?.Sales ?? 0m, cash?.Count ?? 0,
            unknown?.Sales ?? 0m, unknown?.Count ?? 0);
    }

    private readonly record struct SalesPaymentSummary(
        decimal GrossSales,
        int Transactions,
        decimal CardSales,
        int CardTransactions,
        decimal CashSales,
        int CashTransactions,
        decimal UnknownSales,
        int UnknownTransactions);
}
