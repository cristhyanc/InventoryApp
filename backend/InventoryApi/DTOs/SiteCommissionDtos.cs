using System.Text.Json.Serialization;

using Inventory.Domain.FinancialConfiguration;

namespace InventoryApi.DTOs;

/// <summary>
/// A new site commission agreement.
///
/// <para>Issue #1420 added <paramref name="CommissionType"/> and <paramref name="AmountPerTransaction"/>
/// and made the rate and basis optional. A body that names no type is a percentage agreement, read
/// exactly as before - so the existing agreement form keeps working unchanged - and a per-transaction
/// agreement carries an amount and neither a rate nor a basis. <c>SiteCommissionAgreementTermsPolicy</c>
/// decides which combinations are accepted.</para>
///
/// <para>Issue #1421 added <c>PaidTo</c>, the party the agreement is paid to. Nothing at all,
/// whitespace and every spelling of "Site" are the site itself and are stored as blank, so a site can
/// never become two parties; a named party is stored trimmed and may be at most 100 characters. A
/// body that omits it adds the site's own agreement, exactly as every body did before the field
/// existed.</para>
/// </summary>
public record SiteCommissionAgreementDto(long SiteId, DateTime EffectiveFrom, DateTime? EffectiveTo, decimal? CommissionRate,
    CommissionFrequency Frequency, CommissionBasis? Basis, int? PaymentDueDaysAfterPeriodEnd,
    CommissionType? CommissionType = null, decimal? AmountPerTransaction = null, string? PaidTo = null);

/// <summary>
/// The date an existing agreement is to stop covering sales after, inclusive (issue #1254).
///
/// <para>It carries the end date and nothing else: which agreement is being ended is the route, and
/// the rate, start date, frequency, basis and due days of an agreement are not editable - correcting
/// one would rewrite commission already reported, which the repository owner's decision of 14
/// November 2026 keeps out.</para>
/// </summary>
/// <param name="EndDate">
/// The date the agreement is to stop covering sales after, inclusive. Marked
/// <see cref="JsonRequiredAttribute"/> so a body that omits it is refused outright rather than bound
/// to <c>default(DateTime)</c> - the field is a <c>DateTime</c>, so an under-posted body would
/// otherwise reach the rule as 1 January 0001 and be refused with a sentence about the agreement's
/// start date, which is not what went wrong.
/// </param>
public record EndSiteCommissionAgreementDto([property: JsonRequired] DateTime EndDate);
public record SiteCommissionMachineDto(long MachineId, string MachineName, int TransactionCount, decimal GrossSales, decimal CardSales, decimal CashSales, decimal EligibleSales, decimal CommissionDue, bool IsComplete = true, bool HasConfigurationGap = false, bool HasOverlap = false)
{
    /// <summary>How many of this machine's sales a per-transaction agreement charged (issue #1420).</summary>
    public int ChargedTransactionCount { get; init; }
}
public record SiteCommissionProductDto(string ProductName, int TotalVends, decimal TotalSales);

/// <summary>
/// One stretch of a party's own terms within the period, with what those terms charged (issue #1443).
/// A party's <c>commissionDue</c> is the sum of its segments, and a party with one set of terms has
/// exactly one segment carrying that party's own figures.
/// </summary>
/// <param name="CommissionType">How this segment's terms charge: a percentage or a fixed amount.</param>
/// <param name="CommissionRate">The rate of a percentage segment; null otherwise.</param>
/// <param name="Basis">The basis of a percentage segment; null otherwise.</param>
/// <param name="AmountPerTransaction">
/// The amount a per-transaction segment is paid for each charged sale; null otherwise.
/// </param>
/// <param name="Ranges">
/// Every stretch of the period these terms covered, earliest first and never empty, each clamped to
/// the report's own period. A party that returned to an earlier amount carries two of them under that
/// one amount, so no range ever names a date the terms did not charge.
/// </param>
/// <param name="EligibleSales">The sales this segment's commission is measured on.</param>
/// <param name="ChargedTransactionCount">
/// How many sales this segment was paid a per-transaction amount for; 0 for a percentage segment.
/// </param>
/// <param name="CommissionDue">What these terms owe for the dates they covered.</param>
public record SiteCommissionTermSegmentDto(
    CommissionType CommissionType,
    decimal? CommissionRate,
    CommissionBasis? Basis,
    decimal? AmountPerTransaction,
    IReadOnlyList<SiteCommissionTermDateRangeDto> Ranges,
    decimal EligibleSales,
    int ChargedTransactionCount,
    decimal CommissionDue);

/// <summary>
/// One unbroken stretch of dates that one set of a party's terms covered (issue #1443), both ends
/// inclusive. Several of them under one set of terms are a party that returned to an amount it was paid
/// earlier, or the same amount restarted after a break in its coverage; contiguous identical terms are
/// one stretch.
/// </summary>
/// <param name="From">The first date of the stretch, clamped to the report's period.</param>
/// <param name="To">The last date of the stretch, clamped the same way.</param>
public record SiteCommissionTermDateRangeDto(DateTime From, DateTime To);

/// <summary>
/// What one party is owed for a site in the period (issue #1421). The site row's
/// <c>commissionDue</c> is the sum of these, and its own rate, basis, type and amount describe one
/// representative agreement - so a site paid several parties is read here.
/// </summary>
public record SiteCommissionPartyDto(
    string PaidTo,
    CommissionType? CommissionType,
    decimal? CommissionRate,
    CommissionBasis? Basis,
    decimal? AmountPerTransaction,
    decimal EligibleSales,
    int ChargedTransactionCount,
    decimal CommissionDue)
{
    /// <summary>
    /// Whether every one of the period's sales resolved for <em>this</em> party (issue #1421), which
    /// is what makes <c>commissionDue</c> the amount owed rather than the amount so far. Another
    /// party's gap or overlap never clears this flag, and the site row's own
    /// <c>hasConfigurationGap</c>/<c>hasOverlap</c> keep describing the combined figure.
    /// </summary>
    public bool IsComplete { get; init; } = true;

    /// <summary>Whether this party's own agreements leave one or more of the period's sales uncovered.</summary>
    public bool HasConfigurationGap { get; init; }

    /// <summary>Whether two of this party's agreements covered one or more of the period's sales.</summary>
    public bool HasOverlap { get; init; }

    /// <summary>Why this party's amount is partial; null when it is complete.</summary>
    public string? DataQuality { get; init; }

    /// <summary>
    /// This party's commission split by the terms it was charged on (issue #1443), earliest dates
    /// first: the type, the rate or the amount per transaction, the basis, every stretch of the period
    /// those terms covered, the eligible sales, the charged transactions and the commission due.
    /// <c>commissionDue</c>, <c>eligibleSales</c> and <c>chargedTransactionCount</c> above are the
    /// sums of these, and a party with one set of terms has exactly one segment.
    /// </summary>
    public IReadOnlyList<SiteCommissionTermSegmentDto> Segments { get; init; } = [];
}
public record SiteCommissionRowDto(long SiteId, string SiteName, DateTime PeriodStart, DateTime PeriodEnd, CommissionFrequency Frequency,
    CommissionBasis? Basis, decimal GrossSales, decimal CardSales, decimal CashSales, decimal EligibleSales, decimal? CommissionRate,
    decimal CommissionDue, IReadOnlyList<SiteCommissionMachineDto> Machines,
    IReadOnlyList<SiteCommissionProductDto> Products,
    string? DataQuality = null)
{
    public bool HasConfigurationGap { get; init; }
    public bool HasOverlap { get; init; }
    public bool UsesMultipleRates { get; init; }

    /// <summary>
    /// The displayed agreement's type (issue #1420). A per-transaction agreement has a null
    /// <c>CommissionRate</c> and <c>Basis</c> and carries <see cref="AmountPerTransaction"/> instead.
    /// </summary>
    public CommissionType CommissionType { get; init; }

    /// <summary>The displayed per-transaction agreement's amount; null for a percentage one.</summary>
    public decimal? AmountPerTransaction { get; init; }

    /// <summary>How many of the site's sales a per-transaction agreement charged (issue #1420).</summary>
    public int ChargedTransactionCount { get; init; }

    /// <summary>
    /// What each party is owed (issue #1421), the site itself first and the named parties after it by
    /// name. <c>commissionDue</c> is the sum of these rows.
    /// </summary>
    public IReadOnlyList<SiteCommissionPartyDto> Parties { get; init; } = [];
}
public record SiteCommissionReportDto(DateTime From, DateTime To, IReadOnlyList<SiteCommissionRowDto> Rows)
{
    /// <summary>
    /// Whether this is an answer about commission at all (issue #731). <c>false</c> only when the
    /// provider is not usable, where the empty row list means "nothing could be calculated" and must
    /// never be read as "no site is owed anything"; the request still succeeds with <c>200</c>,
    /// because an unconnected provider is a state of this business and not a failure of the call.
    /// </summary>
    public bool IsAvailable { get; init; } = true;

    /// <summary>
    /// The stable reason code for an unavailable report - <c>NayaxNotConnected</c> or
    /// <c>PermissionNotGranted</c>, the same two codes the reorder and dashboard surfaces publish -
    /// and null for an available one. A code a client branches on, never a sentence to display.
    /// </summary>
    public string? UnavailableReason { get; init; }

    /// <summary>The one sentence that explains an unavailable report; null for an available one.</summary>
    public string? UnavailableDetail { get; init; }
}
