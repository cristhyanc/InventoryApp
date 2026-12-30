using System.Globalization;
using Inventory.Application.Reporting.Export;

namespace Inventory.Application.Commissions;

/// <summary>
/// The Commission report's CSV/XLSX rows (issue #1421), built from the same
/// <see cref="GetSiteCommissionReport"/> result the API response is built from - so the file and the
/// screen cannot disagree and no financial formula is reimplemented here.
///
/// <para><strong>One line per site, one per site and party, and one per site, party and term
/// segment</strong> (issue #1443). A site's own line carries the figures it always had - its
/// transactions, gross, card and cash sales, commissionable sales and commission due - and each
/// party's line beside it carries what that party is paid and what it is paid on. The site line's
/// commission due is the sum of its party lines, each party line's is the sum of its segment lines,
/// and a party or segment line deliberately carries no transaction, gross, card or cash figure: those
/// belong to the site's sales and are counted once, however many parties are paid for them.</para>
///
/// <para>A segment line's <c>Coverage</c> column states every stretch of the period its own terms
/// covered, so a party whose amount per transaction changed mid-period is read in the file as $0.10 to
/// 15 December and $0.20 after it, rather than one figure with no terms at all. Its
/// <c>PeriodStart</c>/<c>PeriodEnd</c> repeat that stretch when the terms covered exactly one, and are
/// blank when they covered several - two dates cannot name two intervals without claiming the days
/// between them, which belong to another set of terms or to a gap.</para>
///
/// <para><strong>A party line warns when that party's own coverage is incomplete</strong>, and
/// <strong>a site total names a party and its terms only when both are derived from the one party
/// that was paid</strong> - otherwise those fields are blank, because a name from one agreement
/// beside a rate from another describes a party that is paid neither.</para>
///
/// <para>An unavailable report (issue #731) is one marked line carrying the reason, never an empty
/// file that reads as a site owing nothing.</para>
/// </summary>
public sealed class GetSiteCommissionExportRows
{
    private readonly IGetSiteCommissionReport _report;

    public GetSiteCommissionExportRows(IGetSiteCommissionReport report)
    {
        _report = report;
    }

    /// <summary>The value of the <c>Line</c> column on a site's own totals line.</summary>
    public const string SiteTotalLine = "Site total";

    /// <summary>The value of the <c>Line</c> column on one party's line.</summary>
    public const string PartyLine = "Party";

    /// <summary>
    /// The value of the <c>Line</c> column on one party's term segment (issue #1443). Its
    /// <c>Coverage</c> column states the dates of the period those terms covered rather than the whole
    /// period, which is what makes a file say that JNV Vending was paid $0.10 to 15 December and $0.20
    /// after it.
    /// </summary>
    public const string SegmentLine = "Segment";

    /// <summary>The value of the <c>Line</c> column of an unavailable report's one line.</summary>
    public const string UnavailableLine = "Unavailable";

    private const string DateFormat = "yyyy-MM-dd";

    /// <summary>
    /// What separates the two dates of one covered stretch in the <c>Coverage</c> column, and what
    /// separates one stretch from the next: "2026-12-01..2026-12-10; 2026-12-21..2026-12-31".
    /// </summary>
    private const string RangeSeparator = "..";

    private const string RangeListSeparator = "; ";

    /// <summary>
    /// The file's column headings, named once so that the heading a reader sees and the cell a line
    /// fills are the same name and cannot drift apart as line kinds are added.
    /// </summary>
    private static class Column
    {
        public const string Line = "Line";
        public const string SiteId = "SiteId";
        public const string Site = "Site";
        public const string PeriodStart = "PeriodStart";
        public const string PeriodEnd = "PeriodEnd";

        /// <summary>
        /// Every stretch of the period one segment's terms covered (issue #1443), and blank on every
        /// other line kind - a site total and a party line already cover the whole period in
        /// <see cref="PeriodStart"/> and <see cref="PeriodEnd"/>.
        /// </summary>
        public const string Coverage = "Coverage";

        public const string PaidTo = "PaidTo";
        public const string CommissionType = "CommissionType";
        public const string CommissionRate = "CommissionRate";
        public const string AmountPerTransaction = "AmountPerTransaction";
        public const string CommissionBasis = "CommissionBasis";
        public const string Transactions = "Transactions";
        public const string GrossSales = "GrossSales";
        public const string CardSales = "CardSales";
        public const string CashSales = "CashSales";
        public const string EligibleSales = "EligibleSales";
        public const string ChargedTransactions = "ChargedTransactions";
        public const string CommissionDue = "CommissionDue";
        public const string DataQuality = "DataQuality";
    }

    private static readonly string[] Header =
    [
        Column.Line, Column.SiteId, Column.Site, Column.PeriodStart, Column.PeriodEnd, Column.Coverage,
        Column.PaidTo, Column.CommissionType, Column.CommissionRate, Column.AmountPerTransaction,
        Column.CommissionBasis, Column.Transactions, Column.GrossSales, Column.CardSales,
        Column.CashSales, Column.EligibleSales, Column.ChargedTransactions, Column.CommissionDue,
        Column.DataQuality
    ];

    public async Task<ReportExportTable> Handle(
        DateTime from, DateTime to, long? siteId, CancellationToken cancellationToken)
    {
        var report = await _report.Handle(from, to, siteId, cancellationToken).ConfigureAwait(false);

        var rows = new List<IReadOnlyList<string>> { Header };

        if (!report.IsAvailable)
        {
            var reason = report.UnavailableReason is { } unavailable
                ? SiteCommissionUnavailableReasons.Describe(unavailable)
                : string.Empty;
            rows.Add(Line(UnavailableLine, cells =>
            {
                cells[Index(Column.PeriodStart)] = report.From.ToString(DateFormat, CultureInfo.InvariantCulture);
                cells[Index(Column.PeriodEnd)] = report.To.ToString(DateFormat, CultureInfo.InvariantCulture);
                cells[Index(Column.DataQuality)] = reason;
            }));
            return new ReportExportTable(rows, "Commission");
        }

        foreach (var site in report.Rows)
        {
            // A site total names a party and states terms only when both come from the one party
            // that was actually paid, and is blank otherwise. Taking the name from the sole
            // contributing party while taking the terms from the site's representative agreement
            // could label JNV Vending with the site's own $0.20 when the site's agreement starts
            // after the period - a party shown at a rate that is not its own.
            var sole = site.Parties.Count == 1 && site.Parties[0].CommissionType is not null
                ? site.Parties[0]
                : null;
            rows.Add(Line(SiteTotalLine, cells =>
            {
                SiteCells(cells, site);
                cells[Index(Column.PaidTo)] = sole?.PaidTo ?? string.Empty;
                cells[Index(Column.CommissionType)] = sole?.CommissionType?.ToString() ?? string.Empty;
                cells[Index(Column.CommissionRate)] = Number(sole?.CommissionRate);
                cells[Index(Column.AmountPerTransaction)] = Number(sole?.AmountPerTransaction);
                cells[Index(Column.CommissionBasis)] = sole?.Basis?.ToString() ?? string.Empty;
                cells[Index(Column.Transactions)] = site.Machines.Sum(machine => machine.TransactionCount)
                    .ToString(CultureInfo.InvariantCulture);
                cells[Index(Column.GrossSales)] = Number(site.GrossSales);
                cells[Index(Column.CardSales)] = Number(site.CardSales);
                cells[Index(Column.CashSales)] = Number(site.CashSales);
                cells[Index(Column.EligibleSales)] = Number(site.EligibleSales);
                cells[Index(Column.ChargedTransactions)] =
                    site.ChargedTransactionCount.ToString(CultureInfo.InvariantCulture);
                cells[Index(Column.CommissionDue)] = Number(site.CommissionDue);
                cells[Index(Column.DataQuality)] = site.DataQuality ?? string.Empty;
            }));

            foreach (var party in site.Parties)
            {
                rows.Add(Line(PartyLine, cells =>
                {
                    SiteCells(cells, site);
                    cells[Index(Column.PaidTo)] = party.PaidTo;
                    cells[Index(Column.CommissionType)] = party.CommissionType?.ToString() ?? string.Empty;
                    cells[Index(Column.CommissionRate)] = Number(party.CommissionRate);
                    cells[Index(Column.AmountPerTransaction)] = Number(party.AmountPerTransaction);
                    cells[Index(Column.CommissionBasis)] = party.Basis?.ToString() ?? string.Empty;
                    cells[Index(Column.EligibleSales)] = Number(party.EligibleSales);
                    cells[Index(Column.ChargedTransactions)] =
                        party.ChargedTransactionCount.ToString(CultureInfo.InvariantCulture);
                    cells[Index(Column.CommissionDue)] = Number(party.CommissionDue);
                    // A party whose own coverage is incomplete warns on its own line, so a partial
                    // subtotal is not read as a settled amount in a file either; the wording is the
                    // report's own, so the file and the screen say the same thing.
                    cells[Index(Column.DataQuality)] = party.DataQuality ?? string.Empty;
                }));

                // One line per segment of that party (issue #1443): the terms, the dates of the
                // period they covered, and what they owe - so a party whose amount changed shows
                // the commission under each amount in the file as well as on the screen. The
                // segments of a party sum to its line, so the file carries both without double
                // counting: a reader totals one Line value, never a mixture.
                foreach (var segment in party.Segments)
                {
                    rows.Add(Line(SegmentLine, cells =>
                    {
                        SiteCells(cells, site);
                        // Coverage is the whole answer; PeriodStart/PeriodEnd repeat it only when
                        // these terms covered one unbroken stretch. A party that returned to an
                        // earlier amount covered two of them, and a pair of dates could only name
                        // both by spanning the days between - days another set of terms charged, or
                        // none did - so they are left blank rather than claiming them.
                        cells[Index(Column.Coverage)] = Coverage(segment.Ranges);
                        var one = segment.Ranges.Count == 1 ? segment.Ranges[0] : null;
                        cells[Index(Column.PeriodStart)] = Date(one?.From);
                        cells[Index(Column.PeriodEnd)] = Date(one?.To);
                        cells[Index(Column.PaidTo)] = party.PaidTo;
                        cells[Index(Column.CommissionType)] = segment.CommissionType.ToString();
                        cells[Index(Column.CommissionRate)] = Number(segment.CommissionRate);
                        cells[Index(Column.AmountPerTransaction)] = Number(segment.AmountPerTransaction);
                        cells[Index(Column.CommissionBasis)] = segment.Basis?.ToString() ?? string.Empty;
                        cells[Index(Column.EligibleSales)] = Number(segment.EligibleSales);
                        cells[Index(Column.ChargedTransactions)] =
                            segment.ChargedTransactionCount.ToString(CultureInfo.InvariantCulture);
                        cells[Index(Column.CommissionDue)] = Number(segment.CommissionDue);
                    }));
                }
            }
        }

        return new ReportExportTable(rows, "Commission");
    }

    private static void SiteCells(string[] cells, SiteCommissionReportRow site)
    {
        cells[Index(Column.SiteId)] = site.SiteId.ToString(CultureInfo.InvariantCulture);
        cells[Index(Column.Site)] = site.SiteName;
        cells[Index(Column.PeriodStart)] = site.PeriodStart.ToString(DateFormat, CultureInfo.InvariantCulture);
        cells[Index(Column.PeriodEnd)] = site.PeriodEnd.ToString(DateFormat, CultureInfo.InvariantCulture);
    }

    private static List<string> Line(string line, Action<string[]> fill)
    {
        var cells = new string[Header.Length];
        Array.Fill(cells, string.Empty);
        cells[0] = line;
        fill(cells);
        return [.. cells];
    }

    private static int Index(string column) => Array.IndexOf(Header, column);

    private static string Number(decimal? value) =>
        value?.ToString(CultureInfo.InvariantCulture) ?? string.Empty;

    private static string Date(DateTime? value) =>
        value?.ToString(DateFormat, CultureInfo.InvariantCulture) ?? string.Empty;

    /// <summary>
    /// Every stretch one segment's terms covered, as the file states them:
    /// <c>2026-12-01..2026-12-10; 2026-12-21..2026-12-31</c>, both ends of each stretch inclusive and
    /// in the same date format every other column uses.
    /// </summary>
    private static string Coverage(IReadOnlyList<SiteCommissionTermDateRange> ranges) =>
        string.Join(
            RangeListSeparator,
            ranges.Select(range => $"{Date(range.From)}{RangeSeparator}{Date(range.To)}"));
}
