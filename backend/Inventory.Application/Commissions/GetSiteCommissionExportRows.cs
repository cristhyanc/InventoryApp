using System.Globalization;
using Inventory.Application.Reporting.Export;

namespace Inventory.Application.Commissions;

/// <summary>
/// The Commission report's CSV/XLSX rows (issue #1421), built from the same
/// <see cref="GetSiteCommissionReport"/> result the API response is built from - so the file and the
/// screen cannot disagree and no financial formula is reimplemented here.
///
/// <para><strong>One line per site, and one per site and party.</strong> A site's own line carries
/// the figures it always had - its transactions, gross, card and cash sales, commissionable sales
/// and commission due - and each party's line beside it carries what that party is paid and what it
/// is paid on. The site line's commission due is the sum of its party lines, and a party line
/// deliberately carries no transaction, gross, card or cash figure: those belong to the site's sales
/// and are counted once, however many parties are paid for them.</para>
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

    /// <summary>The value of the <c>Line</c> column of an unavailable report's one line.</summary>
    public const string UnavailableLine = "Unavailable";

    private const string DateFormat = "yyyy-MM-dd";

    private static readonly string[] Header =
    [
        "Line", "SiteId", "Site", "PeriodStart", "PeriodEnd", "PaidTo", "CommissionType",
        "CommissionRate", "AmountPerTransaction", "CommissionBasis", "Transactions", "GrossSales",
        "CardSales", "CashSales", "EligibleSales", "ChargedTransactions", "CommissionDue", "DataQuality"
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
                cells[Index("PeriodStart")] = report.From.ToString(DateFormat, CultureInfo.InvariantCulture);
                cells[Index("PeriodEnd")] = report.To.ToString(DateFormat, CultureInfo.InvariantCulture);
                cells[Index("DataQuality")] = reason;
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
                cells[Index("PaidTo")] = sole?.PaidTo ?? string.Empty;
                cells[Index("CommissionType")] = sole?.CommissionType?.ToString() ?? string.Empty;
                cells[Index("CommissionRate")] = Number(sole?.CommissionRate);
                cells[Index("AmountPerTransaction")] = Number(sole?.AmountPerTransaction);
                cells[Index("CommissionBasis")] = sole?.Basis?.ToString() ?? string.Empty;
                cells[Index("Transactions")] = site.Machines.Sum(machine => machine.TransactionCount)
                    .ToString(CultureInfo.InvariantCulture);
                cells[Index("GrossSales")] = Number(site.GrossSales);
                cells[Index("CardSales")] = Number(site.CardSales);
                cells[Index("CashSales")] = Number(site.CashSales);
                cells[Index("EligibleSales")] = Number(site.EligibleSales);
                cells[Index("ChargedTransactions")] = site.ChargedTransactionCount.ToString(CultureInfo.InvariantCulture);
                cells[Index("CommissionDue")] = Number(site.CommissionDue);
                cells[Index("DataQuality")] = site.DataQuality ?? string.Empty;
            }));

            foreach (var party in site.Parties)
            {
                rows.Add(Line(PartyLine, cells =>
                {
                    SiteCells(cells, site);
                    cells[Index("PaidTo")] = party.PaidTo;
                    cells[Index("CommissionType")] = party.CommissionType?.ToString() ?? string.Empty;
                    cells[Index("CommissionRate")] = Number(party.CommissionRate);
                    cells[Index("AmountPerTransaction")] = Number(party.AmountPerTransaction);
                    cells[Index("CommissionBasis")] = party.Basis?.ToString() ?? string.Empty;
                    cells[Index("EligibleSales")] = Number(party.EligibleSales);
                    cells[Index("ChargedTransactions")] = party.ChargedTransactionCount.ToString(CultureInfo.InvariantCulture);
                    cells[Index("CommissionDue")] = Number(party.CommissionDue);
                    // A party whose own coverage is incomplete warns on its own line, so a partial
                    // subtotal is not read as a settled amount in a file either; the wording is the
                    // report's own, so the file and the screen say the same thing.
                    cells[Index("DataQuality")] = party.DataQuality ?? string.Empty;
                }));
            }
        }

        return new ReportExportTable(rows, "Commission");
    }

    private static void SiteCells(string[] cells, SiteCommissionReportRow site)
    {
        cells[Index("SiteId")] = site.SiteId.ToString(CultureInfo.InvariantCulture);
        cells[Index("Site")] = site.SiteName;
        cells[Index("PeriodStart")] = site.PeriodStart.ToString(DateFormat, CultureInfo.InvariantCulture);
        cells[Index("PeriodEnd")] = site.PeriodEnd.ToString(DateFormat, CultureInfo.InvariantCulture);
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
}
