using Inventory.Domain.FinancialConfiguration;

namespace Inventory.Application.Commissions;

public sealed record SiteCommissionMachineReportRow(
    long MachineId,
    string MachineName,
    int TransactionCount,
    decimal GrossSales,
    decimal CardSales,
    decimal CashSales,
    decimal EligibleSales,
    decimal CommissionDue,
    bool IsComplete = true,
    bool HasConfigurationGap = false,
    bool HasOverlap = false)
{
    /// <summary>
    /// How many of this machine's sales a per-transaction agreement charged its amount on
    /// (issue #1420); 0 when every sale was charged by percentage or by nothing.
    /// </summary>
    public int ChargedTransactionCount { get; init; }

    /// <summary>
    /// The rate, only when one percentage agreement charged every sale of this machine in the period
    /// (issue #1420), and <see langword="null"/> otherwise - a per-transaction agreement, two
    /// agreements, a sale no agreement covered, or a site with no agreement at all (whose commission
    /// is a valid zero amount, with no rate) - so no made-up percentage is ever shown. <see cref="CommissionDue"/> stays
    /// the authoritative figure.
    /// </summary>
    public decimal? SinglePercentageRate { get; init; }
}

public sealed record SiteCommissionProductReportRow(
    string ProductName,
    int TotalVends,
    decimal TotalSales);

/// <summary>
/// One stretch of a party's own terms within the period, with what those terms charged (issue #1443).
///
/// <para>A party whose amount per transaction (or rate) changed during the period is owed commission
/// under each of them - JNV Vending at $0.10 until 15 December and $0.20 from 16 December - and
/// <see cref="SiteCommissionPartyReportRow.CommissionDue"/> alone cannot say which part is which. One
/// segment is one set of terms: a party with one set of terms has exactly one segment, and its
/// figures are the party's own.</para>
///
/// <para>Segments are keyed by the <em>terms</em> rather than by the agreement that carried them, so
/// the party's own type, rate, basis and amount are reportable exactly when there is one segment. Two
/// agreements with identical terms are therefore one segment - and <see cref="Ranges"/> is how it says
/// which dates they covered, because those terms may have charged more than one stretch of the period
/// ($0.10, then $0.20, then $0.10 again, or the same amount restarted after a break).</para>
/// </summary>
/// <param name="CommissionType">How this segment's terms charge: a percentage or a fixed amount.</param>
/// <param name="CommissionRate">The rate of a percentage segment; <see langword="null"/> otherwise.</param>
/// <param name="Basis">The basis of a percentage segment; <see langword="null"/> otherwise.</param>
/// <param name="AmountPerTransaction">
/// The amount a per-transaction segment is paid for every charged sale; <see langword="null"/>
/// otherwise.
/// </param>
/// <param name="Ranges">
/// Every stretch of the period these terms covered, earliest first and never empty, each clamped to
/// the report's own period: a segment never names a date outside the report, and never a date another
/// set of terms charged or none did.
/// </param>
/// <param name="EligibleSales">The sales this segment's commission is measured on.</param>
/// <param name="ChargedTransactionCount">
/// How many sales this segment was paid a per-transaction amount for; <c>0</c> for a percentage
/// segment.
/// </param>
/// <param name="CommissionDue">What these terms owe for the dates they covered.</param>
public sealed record SiteCommissionTermSegmentReportRow(
    CommissionType CommissionType,
    decimal? CommissionRate,
    CommissionBasis? Basis,
    decimal? AmountPerTransaction,
    IReadOnlyList<SiteCommissionTermDateRange> Ranges,
    decimal EligibleSales,
    int ChargedTransactionCount,
    decimal CommissionDue);

/// <summary>
/// One unbroken stretch of dates that one set of a party's terms covered within the period (issue
/// #1443), both ends inclusive.
///
/// <para>A set of terms can cover several of them, because a party may return to an amount it was paid
/// earlier - $0.10 on 1-10 December, $0.20 on 11-20 and $0.10 again on 21-31 - or restart the same
/// amount after a break. One <c>From</c> and one <c>To</c> per segment could only answer that by
/// spanning the days in between, which would report the $0.20 days as charged $0.10 as well; a list of
/// the intervals says exactly which dates those terms charged, with no date of another segment or of a
/// gap inside it. <strong>Contiguous identical terms are one range</strong>: an agreement that ended on
/// 15 December with the same amount restarting on the 16th charged an unbroken stretch, and two ranges
/// there would suggest a break the party did not have.</para>
/// </summary>
/// <param name="From">The first date of the stretch, clamped to the report's period.</param>
/// <param name="To">The last date of the stretch, clamped the same way.</param>
public sealed record SiteCommissionTermDateRange(DateTime From, DateTime To);

/// <summary>
/// What one party is owed for a site's sales in the period (issue #1421). A site may be paid several
/// parties at once - $0.10 per transaction to JNV Vending and $0.20 to the site itself - and the
/// site's <see cref="SiteCommissionReportRow.CommissionDue"/> is the sum of these rows.
/// </summary>
/// <param name="PaidTo">
/// The party as it is shown: the stored Paid to, and "Site" for the site itself.
/// </param>
/// <param name="CommissionType">
/// How this party's commission is charged, and <see langword="null"/> when its own agreement changed
/// within the period, where no single set of terms describes it.
/// </param>
/// <param name="CommissionRate">The rate of a percentage party; <see langword="null"/> otherwise.</param>
/// <param name="Basis">The basis of a percentage party; <see langword="null"/> otherwise.</param>
/// <param name="AmountPerTransaction">
/// The amount a per-transaction party is paid for every charged sale; <see langword="null"/>
/// otherwise.
/// </param>
/// <param name="EligibleSales">The sales this party's commission is measured on.</param>
/// <param name="ChargedTransactionCount">
/// How many sales this party was paid a per-transaction amount for; <c>0</c> for a percentage party.
/// </param>
/// <param name="CommissionDue">What this party is owed for the period.</param>
public sealed record SiteCommissionPartyReportRow(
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
    /// The sentence a party whose own agreements leave a date uncovered carries, so a partial
    /// subtotal says so wherever it is read.
    /// </summary>
    public const string ConfigurationGapWarning =
        "This party's commission agreements do not cover one or more of the period's sales, so the amount shown for it is partial.";

    /// <summary>The sentence a party with two agreements over one date carries.</summary>
    public const string OverlapWarning =
        "Overlapping commission agreements cover one or more of the period's sales for this party, so the amount shown for it is partial.";

    /// <summary>
    /// Whether one or more of the period's sales fell on a date this party's own agreements do not
    /// cover (issue #1421). The amount above is then what resolved and not what is owed.
    /// </summary>
    public bool HasConfigurationGap { get; init; }

    /// <summary>
    /// Whether two of this party's agreements covered one or more of the period's sales, where it
    /// charges nothing at all for those sales.
    /// </summary>
    public bool HasOverlap { get; init; }

    /// <summary>
    /// Whether every one of the period's sales resolved for this party, which is what makes
    /// <see cref="CommissionDue"/> the amount owed rather than the amount so far. One party's
    /// incomplete coverage never makes another party's row incomplete.
    /// </summary>
    public bool IsComplete => !HasConfigurationGap && !HasOverlap;

    /// <summary>
    /// This party's commission split by the terms it was charged on (issue #1443), earliest dates
    /// first. <see cref="CommissionDue"/>, <see cref="EligibleSales"/> and
    /// <see cref="ChargedTransactionCount"/> are the sums of these segments, and a party with one set
    /// of terms has exactly one segment carrying the party's own figures - so
    /// <see cref="CommissionType"/>, <see cref="CommissionRate"/>, <see cref="Basis"/> and
    /// <see cref="AmountPerTransaction"/> are reportable exactly when there is one segment here.
    /// </summary>
    public IReadOnlyList<SiteCommissionTermSegmentReportRow> Segments { get; init; } = [];

    /// <summary>
    /// Why this party's amount is partial, and <see langword="null"/> when it is complete - the one
    /// wording the API response and the CSV/XLSX party line both carry, so the file and the screen
    /// warn identically.
    /// </summary>
    public string? DataQuality => (HasOverlap, HasConfigurationGap) switch
    {
        (false, false) => null,
        (true, false) => OverlapWarning,
        (false, true) => ConfigurationGapWarning,
        _ => $"{OverlapWarning} {ConfigurationGapWarning}"
    };
}

public sealed record SiteCommissionReportRow(
    long SiteId,
    string SiteName,
    DateTime PeriodStart,
    DateTime PeriodEnd,
    CommissionFrequency Frequency,
    CommissionBasis? Basis,
    decimal GrossSales,
    decimal CardSales,
    decimal CashSales,
    decimal EligibleSales,
    decimal? CommissionRate,
    decimal CommissionDue,
    IReadOnlyList<SiteCommissionMachineReportRow> Machines,
    IReadOnlyList<SiteCommissionProductReportRow> Products,
    string? DataQuality = null)
{
    public bool HasConfigurationGap { get; init; }
    public bool HasOverlap { get; init; }

    /// <summary>
    /// Whether the period's sales were charged on more than one set of terms - two rates, two
    /// amounts per transaction, or a percentage and a per-transaction agreement (issue #1420 widened
    /// it from rates alone).
    /// </summary>
    public bool UsesMultipleRates { get; init; }

    /// <summary>
    /// The displayed agreement's type (issue #1420); <see cref="Inventory.Domain.FinancialConfiguration.CommissionType.Percentage"/>
    /// for a site with no agreement, as before the type existed.
    /// </summary>
    public CommissionType CommissionType { get; init; } = CommissionType.Percentage;

    /// <summary>
    /// The displayed agreement's amount per transaction; <see langword="null"/> unless it is a
    /// per-transaction agreement (issue #1420).
    /// </summary>
    public decimal? AmountPerTransaction { get; init; }

    /// <summary>
    /// How many of the site's sales in the period a per-transaction agreement charged its amount on
    /// (issue #1420). Counted once per sale however many agreements charge it (issue #1421): a sale
    /// is one transaction whatever the site owes for it.
    /// </summary>
    public int ChargedTransactionCount { get; init; }

    /// <summary>
    /// What each party is owed (issue #1421), the site itself first and the named parties after it
    /// by name. <see cref="CommissionDue"/> is the sum of these rows, and empty means no agreement
    /// charged any of the period's sales. The site row's own
    /// <see cref="CommissionRate"/>, <see cref="Basis"/>, <see cref="CommissionType"/> and
    /// <see cref="AmountPerTransaction"/> describe one representative agreement, so these rows are
    /// where a site paid more than one party is read.
    ///
    /// <para>Each row says whether that party's own coverage was complete, so a partial subtotal is
    /// never read as a settled amount while the parties beside it stay complete. A party whose
    /// coverage resolved on no date at all has no row here and is named in
    /// <see cref="DataQuality"/> instead; <see cref="HasConfigurationGap"/> and
    /// <see cref="HasOverlap"/> keep describing the site's combined figure.</para>
    ///
    /// <para>Each row is itself split into
    /// <see cref="SiteCommissionPartyReportRow.Segments"/> (issue #1443), one per set of terms that
    /// party was charged on, so a party whose amount per transaction changed during the period is
    /// read under each amount rather than as one figure with no terms.</para>
    /// </summary>
    public IReadOnlyList<SiteCommissionPartyReportRow> Parties { get; init; } = [];
}

/// <summary>
/// Why the site commission report could not be produced for this business right now (issue #731,
/// parent #329 decision P9). Commission is calculated per site, and a site is only known from the
/// live Nayax machine fleet's <c>CustomerID</c>, so an unusable provider leaves the report with no
/// sites to report at all - not with sites that owe nothing.
///
/// <para>These are the same two per-feature availability answers issue #726 established for reorder
/// (<c>MachineNeedUnavailableReason</c>), published under the same two codes so a client meets one
/// vocabulary: they say "this feature is unavailable for this business right now", never "this
/// request failed". A transport failure, a cancellation, a <c>401</c> and the support-session
/// refusal are none of them and still propagate.</para>
///
/// <para>Numbered from 1, so no reason is reachable by forgetting to set one.</para>
/// </summary>
public enum SiteCommissionUnavailableReason
{
    /// <summary>
    /// The business has no Nayax credentials an ordinary operation may use - nothing stored, or a
    /// connection the status gate refuses (<c>NotConfigured</c>, <c>NeedsAttention</c>). An operator
    /// has to connect or reconnect Nayax; the stored agreements are unaffected.
    /// </summary>
    NayaxNotConnected = 1,

    /// <summary>
    /// The credentials are usable and Nayax refused the fleet read for lack of permission
    /// (<c>403</c>). One feature's answer, not a verdict on the connection, so nothing here writes a
    /// connection status.
    /// </summary>
    PermissionNotGranted = 2,

    /// <summary>
    /// The business's effective plan does not include the sales provider (issue #967), so the
    /// credential gate refused the fleet read before the stored connection was read and no Nayax
    /// request was made. Distinct from <see cref="NayaxNotConnected"/>: the credentials may be valid
    /// and still saved, and the stored agreements are unaffected either way.
    /// </summary>
    PlanRequired = 3,
}

/// <summary>
/// The stable codes <see cref="SiteCommissionUnavailableReason"/> is published under, written out
/// rather than taken from the enum member so renaming a C# member cannot silently change the API
/// contract. They are deliberately spelled exactly as <c>MachineNeedUnavailableReasons</c> spells
/// the same two answers.
/// </summary>
public static class SiteCommissionUnavailableReasons
{
    /// <summary>The published code for <see cref="SiteCommissionUnavailableReason.NayaxNotConnected"/>.</summary>
    public const string NayaxNotConnected = "NayaxNotConnected";

    /// <summary>The published code for <see cref="SiteCommissionUnavailableReason.PermissionNotGranted"/>.</summary>
    public const string PermissionNotGranted = "PermissionNotGranted";

    /// <summary>
    /// The published code for <see cref="SiteCommissionUnavailableReason.PlanRequired"/> (issue
    /// #967), spelled exactly as every other per-feature vocabulary spells the same answer.
    /// </summary>
    public const string PlanRequired = "PlanRequired";

    /// <exception cref="ArgumentOutOfRangeException">
    /// A reason this vocabulary has never heard of - a value cast from an integer, which an enum
    /// cannot prevent. Refused rather than published under a guessed code.
    /// </exception>
    public static string Code(SiteCommissionUnavailableReason reason) => reason switch
    {
        SiteCommissionUnavailableReason.NayaxNotConnected => NayaxNotConnected,
        SiteCommissionUnavailableReason.PermissionNotGranted => PermissionNotGranted,
        SiteCommissionUnavailableReason.PlanRequired => PlanRequired,
        _ => throw new ArgumentOutOfRangeException(
            nameof(reason), reason, "Unknown site commission unavailability reason."),
    };

    /// <summary>
    /// The one sentence each reason is explained with, shared by the API response and every report
    /// that composes this one, so a reader meets the same explanation wherever commission is
    /// withheld.
    /// </summary>
    public static string Describe(SiteCommissionUnavailableReason reason) => reason switch
    {
        SiteCommissionUnavailableReason.NayaxNotConnected =>
            "Site commission is unavailable because Nayax is not connected for this business, so no machine can be matched to a site. The amounts shown are not a measured zero.",
        SiteCommissionUnavailableReason.PermissionNotGranted =>
            "Site commission is unavailable because Nayax refused the machine list for lack of permission, so no machine can be matched to a site. The amounts shown are not a measured zero.",
        SiteCommissionUnavailableReason.PlanRequired =>
            "Site commission is unavailable because this business's plan does not include the Nayax connection, so no machine can be matched to a site. The stored agreements are unchanged, and the amounts shown are not a measured zero.",
        _ => throw new ArgumentOutOfRangeException(
            nameof(reason), reason, "Unknown site commission unavailability reason."),
    };
}

public sealed record SiteCommissionReport(
    DateTime From,
    DateTime To,
    IReadOnlyList<SiteCommissionReportRow> Rows)
{
    /// <summary>
    /// Whether this report is an answer about commission at all (issue #731). <see langword="true"/>
    /// for every report built from a fleet read that succeeded, including one that legitimately
    /// found no site. <see langword="false"/> only when the provider is not usable, where the empty
    /// row list means "nothing could be calculated" and must never be read as "no site is owed
    /// anything".
    /// </summary>
    public bool IsAvailable { get; init; } = true;

    /// <summary>
    /// Why it is unavailable, for an unavailable report, and <see langword="null"/> for an available
    /// one - where there is nothing to explain.
    /// </summary>
    public SiteCommissionUnavailableReason? UnavailableReason { get; init; }

    /// <summary>
    /// The unavailable answer: the requested period, no rows at all, and the reason.
    ///
    /// <para>A factory rather than an object initializer so an unavailable report cannot be built
    /// holding a row - the empty list is the only shape this answer has - and so the reason is not
    /// optional in the one case that needs it.</para>
    /// </summary>
    public static SiteCommissionReport Unavailable(
        DateTime from, DateTime to, SiteCommissionUnavailableReason reason) =>
        new(from, to, [])
        {
            IsAvailable = false,
            UnavailableReason = reason,
        };
}
