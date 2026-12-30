using Inventory.Application.Nayax;
using Inventory.Application.Sites;
using Inventory.Application.Time;
using Inventory.Domain.FinancialConfiguration;
using Inventory.Domain.Reporting.ProductMatching;

namespace Inventory.Application.Commissions;

/// <summary>
/// The site commission report use case: matches the business's live Nayax machine fleet to its sites,
/// resolves the effective-dated agreement covering each completed sale, and totals what each site is
/// owed.
///
/// <para><b>It reports commission due, and nothing about payment</b> (issue #1251, the repository
/// owner's decision of 13 November 2026). The application does not record commission payments, so
/// there is no paid, outstanding, status or due-date figure here to be right or wrong for a range
/// other than the one a payment was recorded against.</para>
///
/// <para><b>An unusable provider is an availability answer, not an error</b> (issue #731, parent #329
/// decision P9). A site is known only from the fleet read's <c>CustomerID</c>, so when the fleet is
/// unavailable to this business there is nothing to calculate: this use case answers
/// <see cref="SiteCommissionReport.Unavailable"/> with the reason instead of failing the request and
/// taking the bookkeeping, GST, dashboard and machine profitability reports - all of which compose
/// this one - down with it.</para>
///
/// <para><b>Which sales a period holds and which agreement covers it are two separate questions</b>
/// (issue #1250). Sales are selected between the period's two UTC instants; the agreement is
/// effective-dated, so it is resolved from a <em>date</em> - and since issue #1252 that date is the
/// individual sale's own business date, so a rate that changes at business-day midnight charges the
/// 23:59 sale the old rate and the 00:01 sale the new one.
/// <see cref="HandleBusinessPeriod"/> is what the money reports ask, so their commission is
/// calculated over exactly the sales their revenue counts, and <see cref="Handle"/> - the standalone
/// Commission report's entry point - resolves the requested business dates to the same kind of
/// window through the one business calendar port (issue #1252), so commission due for a month starts
/// at local midnight.</para>
///
/// <para><b>Exactly two answers degrade</b>, the same two <c>CalculateReorderNeeds</c> degrades on:
/// <see cref="NayaxNotConnectedException"/> (no credentials an ordinary operation may use) and
/// <see cref="NayaxPermissionNotGrantedException"/> (usable credentials, and Nayax refused this read
/// for lack of permission). A transport failure, a cancellation, a <c>401</c> that closes the gate
/// and the support-session refusal all propagate: an outage is not a business with no sites, and
/// nothing here writes a connection status.</para>
/// </summary>
public sealed class GetSiteCommissionReport : IGetSiteCommissionReport
{
    private readonly INayaxLynxClient _nayax;
    private readonly ISiteCommissionStore _store;
    private readonly ISiteNameResolver _siteNameResolver;
    private readonly IBusinessCalendar _businessCalendar;

    public GetSiteCommissionReport(
        INayaxLynxClient nayax,
        ISiteCommissionStore store,
        ISiteNameResolver siteNameResolver,
        IBusinessCalendar businessCalendar)
    {
        _nayax = nayax;
        _store = store;
        _siteNameResolver = siteNameResolver;
        _businessCalendar = businessCalendar;
    }

    public Task<SiteCommissionReport> Handle(
        DateTime from,
        DateTime to,
        long? siteId,
        CancellationToken cancellationToken) =>
        HandleBusinessPeriod(
            SiteCommissionBusinessPeriod.ForBusinessDates(_businessCalendar, from, to), siteId, cancellationToken);

    public async Task<SiteCommissionReport> HandleBusinessPeriod(
        SiteCommissionBusinessPeriod period,
        long? siteId,
        CancellationToken cancellationToken)
    {
        // The period's two business dates are what the report reports itself as covering, and its
        // two instants are the only thing that selects sales. Separating them is what lets every
        // money report have its commission calculated over exactly the sales its revenue counts
        // (issue #1250); since issue #1252 the standalone Commission report resolves its own
        // window the same way, so both routes measure one requested range over one window.
        var from = period.FirstBusinessDate.Date;
        var to = period.LastBusinessDate.Date;

        List<NayaxMachine> fleet;
        try
        {
            fleet = await _nayax.GetMachinesAsync(cancellationToken);
        }
        catch (NayaxNotConnectedException exception)
        {
            // No usable connection for this business, or a plan that does not include the provider
            // at all (issue #967), and no request reached Nayax either way: the credential provider
            // refuses before the stored connection is read. The two are reported distinctly, because
            // only one of them asks an operator to reconnect anything.
            return SiteCommissionReport.Unavailable(
                from,
                to,
                exception.RequiredPlan is not null
                    ? SiteCommissionUnavailableReason.PlanRequired
                    : SiteCommissionUnavailableReason.NayaxNotConnected);
        }
        catch (NayaxPermissionNotGrantedException)
        {
            return SiteCommissionReport.Unavailable(from, to, SiteCommissionUnavailableReason.PermissionNotGranted);
        }

        var machines = fleet
            .Where(machine => machine.CustomerID.HasValue && (!siteId.HasValue || machine.CustomerID == siteId))
            .ToList();
        var siteMachines = machines.GroupBy(machine => machine.CustomerID!.Value).ToList();
        var ids = machines.Select(machine => machine.MachineID).ToList();
        var sales = ids.Count == 0
            ? []
            : await _store.GetCompletedSalesAsync(ids, period.StartUtc, period.EndExclusiveUtc, cancellationToken);
        var agreements = await _store.GetAgreementsAsync(siteId, cancellationToken);

        var rows = new List<SiteCommissionReportRow>();
        foreach (var site in siteMachines)
        {
            var siteAgreements = agreements.Where(agreement => agreement.SiteId == site.Key)
                .OrderBy(agreement => agreement.EffectiveFrom).ToList();
            var siteSales = sales.Where(sale => site.Any(machine => machine.MachineID == sale.MachineId)).ToList();
            var salesByMachine = siteSales.GroupBy(sale => sale.MachineId);
            var machineRows = new List<SiteCommissionMachineReportRow>();
            var dataQuality = new List<string>();
            // The distinct terms the period's sales were charged on (issue #1420): a type, a rate and
            // an amount, so two amounts per transaction - or a percentage and a per-transaction
            // agreement - are "multiple rates" exactly as two percentages always were. Since issue
            // #1421 two parties' terms count here too: the displayed rate can only be one of them.
            var effectiveTerms = new HashSet<(CommissionType Type, decimal? Rate, decimal? Amount)>();
            // What each party is owed (issue #1421), keyed by SiteCommissionParty.Key so one party
            // typed two ways stays one party. The site total is the sum of these.
            var parties = new Dictionary<string, SiteCommissionPartyAccumulator>(StringComparer.Ordinal);
            // Which party each gap or overlap belongs to, keyed the same way. A party is in here
            // whether or not anything of its own resolved, which is what lets the site's diagnostics
            // name a party that was never charged at all while the parties beside it stay complete.
            var partyProblems = new Dictionary<string, PartyCoverageProblems>(StringComparer.Ordinal);
            var hasConfigurationGap = false;
            var hasOverlap = false;
            decimal gross = 0, card = 0, cash = 0, eligible = 0, due = 0;
            var chargedTransactions = 0;
            foreach (var machineSales in salesByMachine)
            {
                decimal machineGross = 0, machineCard = 0, machineCash = 0, machineEligible = 0, machineDue = 0;
                var machineChargedTransactions = 0;
                var machineHasConfigurationGap = false;
                var machineHasOverlap = false;
                var machineAgreements = new HashSet<CommissionAgreement>();
                var machineHasUncoveredSale = false;
                foreach (var sale in machineSales)
                {
                    var paymentType = PaymentMethodClassifier.Classify(sale.PaymentMethod);
                    machineGross += sale.SettlementValue;
                    if (paymentType == NayaxPaymentType.Card) machineCard += sale.SettlementValue;
                    if (paymentType == NayaxPaymentType.Cash) machineCash += sale.SettlementValue;

                    // Every agreement covering the sale's own business date (issues #1252 and
                    // #1421): one per party, so an agreement that starts at business-day midnight
                    // covers the 00:01 sale and not the 23:59 one, and a site paid both JNV Vending
                    // and itself is charged both. The sale itself is counted exactly once above,
                    // whatever number of agreements apply.
                    var coverage = EffectiveFinancialConfiguration.ResolveCoverage(
                        siteAgreements, site.Key,
                        _businessCalendar.ToBusinessDate(sale.MachineAuthorizationTime));

                    // Each unresolved party is recorded against its own name (issue #1421), so the
                    // site's combined figure stays provisional exactly as it was while the party
                    // whose subtotal is partial can be flagged on its own row and named below.
                    foreach (var unresolved in coverage.UnresolvedParties)
                    {
                        var problemKey = SiteCommissionParty.Key(unresolved.PaidTo);
                        if (!partyProblems.TryGetValue(problemKey, out var problems))
                            partyProblems[problemKey] = problems = new PartyCoverageProblems(unresolved.PaidTo);
                        if (unresolved.Problem == SiteCommissionCoverageProblem.Overlap)
                        {
                            problems.HasOverlap = true;
                            dataQuality.Add("Overlapping commission agreements cover one or more sales.");
                            hasOverlap = true;
                            machineHasOverlap = true;
                        }
                        else
                        {
                            problems.HasConfigurationGap = true;
                            dataQuality.Add("Commission agreements exist but do not cover one or more sales.");
                            hasConfigurationGap = true;
                            machineHasConfigurationGap = true;
                        }
                    }
                    machineHasUncoveredSale |= coverage.IsIncomplete;

                    foreach (var agreement in coverage.Agreements)
                    {
                        machineAgreements.Add(agreement);
                        effectiveTerms.Add((agreement.CommissionType, agreement.CommissionRate, agreement.AmountPerTransaction));
                        var partyKey = SiteCommissionParty.Key(agreement.PaidTo);
                        if (!parties.TryGetValue(partyKey, out var party))
                            parties[partyKey] = party = new SiteCommissionPartyAccumulator(agreement.PaidTo, from, to);
                        party.Add(agreement, sale.SettlementValue, paymentType);
                        machineDue += SiteCommissionCalculator.CommissionAmount(
                            agreement, sale.SettlementValue, paymentType);
                    }

                    // Commissionable sales stay one figure per sale: the first covering agreement's
                    // (the site's own when it has one) measures it, and each party's own eligible
                    // sales are reported in its own breakdown row. Summing them here would report
                    // twice the sales a site made.
                    if (coverage.Agreements.Count > 0)
                        machineEligible += SiteCommissionCalculator.EligibleSales(
                            coverage.Agreements[0], sale.SettlementValue, paymentType);
                    if (SiteCommissionCalculator.ChargesTransaction(coverage.Agreements, sale.SettlementValue))
                        machineChargedTransactions++;
                }
                var machine = site.First(item => item.MachineID == machineSales.Key);
                machineRows.Add(new(machine.MachineID, machine.MachineName ?? $"Machine {machine.MachineID}",
                    machineSales.Count(), machineGross, machineCard, machineCash, machineEligible, machineDue,
                    !machineHasConfigurationGap && !machineHasOverlap, machineHasConfigurationGap, machineHasOverlap)
                {
                    ChargedTransactionCount = machineChargedTransactions,
                    SinglePercentageRate = SinglePercentageRate(machineAgreements, machineHasUncoveredSale),
                });
                gross += machineGross;
                card += machineCard;
                cash += machineCash;
                eligible += machineEligible;
                due += machineDue;
                chargedTransactions += machineChargedTransactions;
            }

            // The terms the site row displays. The site's own agreements are preferred over a named
            // party's (issue #1421), so a site that has always been paid a percentage shows exactly
            // what it showed before, and a site paid only a named party shows that party's terms;
            // the authoritative figure stays the commission due, and the per-party rows below say
            // which party each amount belongs to.
            var representative = siteAgreements.Where(agreement => SiteCommissionParty.IsSite(agreement.PaidTo)).ToList();
            if (representative.Count == 0)
                representative = siteAgreements;
            var current = representative.LastOrDefault(agreement => agreement.EffectiveFrom <= to)
                ?? representative.LastOrDefault();
            if (effectiveTerms.Count > 1)
                dataQuality.Add("Multiple commission rates or amounts per transaction were used in this period; the displayed rate or amount is representative.");
            // Which parties the gaps and overlaps above belong to (issue #1421). It is stated on the
            // site row because a party whose coverage resolved on no date at all has no row of its
            // own to be flagged on, and a reader otherwise cannot tell whose amount is partial.
            if (partyProblems.Count > 0)
            {
                var affected = partyProblems.Values
                    .OrderBy(problems => problems.IsSite ? 0 : 1)
                    .ThenBy(problems => problems.PaidTo, StringComparer.OrdinalIgnoreCase)
                    .Select(problems => problems.PaidTo);
                dataQuality.Add($"Incomplete commission coverage affects {string.Join(", ", affected)}.");
            }
            var productRows = siteSales
                .GroupBy(sale => string.IsNullOrWhiteSpace(sale.ProductName)
                    ? "Unmapped product"
                    : ProductMatcher.NormalizeName(sale.ProductName))
                .Select(group => new SiteCommissionProductReportRow(
                    group.Key, group.Count(), group.Sum(sale => sale.SettlementValue)))
                .OrderByDescending(product => product.TotalSales)
                .ToList();
            // A site with no agreement keeps the shape it always had - gross sales at a 0 rate - and
            // a per-transaction agreement shows its amount with no rate and no basis (issue #1420).
            var currentIsPerTransaction = current?.CommissionType == CommissionType.PerTransaction;
            var row = new SiteCommissionReportRow(
                site.Key,
                _siteNameResolver.Resolve(site.ToList(), site.Key),
                from,
                to,
                current?.Frequency ?? CommissionFrequency.None,
                current is null ? CommissionBasis.GrossSales : current.Basis,
                gross,
                card,
                cash,
                eligible,
                current is null ? 0m : current.CommissionRate,
                due,
                machineRows,
                productRows,
                dataQuality.Distinct().Any() ? string.Join(" ", dataQuality.Distinct()) : null)
            {
                HasConfigurationGap = hasConfigurationGap,
                HasOverlap = hasOverlap,
                UsesMultipleRates = effectiveTerms.Count > 1,
                CommissionType = current?.CommissionType ?? CommissionType.Percentage,
                AmountPerTransaction = currentIsPerTransaction ? current!.AmountPerTransaction : null,
                ChargedTransactionCount = chargedTransactions,
                Parties = parties
                    .OrderBy(party => party.Value.IsSite ? 0 : 1)
                    .ThenBy(party => party.Value.PaidTo, StringComparer.OrdinalIgnoreCase)
                    .Select(party => party.Value.ToRow(partyProblems.GetValueOrDefault(party.Key)))
                    .ToList(),
            };
            rows.Add(row);
        }

        return new SiteCommissionReport(from, to, rows.OrderBy(row => row.SiteName).ToList());
    }

    /// <summary>
    /// The machine's rate for Machine Profitability's <c>CommissionPercent</c> (issue #1420): the
    /// rate only when one percentage agreement charged every one of its sales, and
    /// <see langword="null"/> otherwise - including a site with no agreement at all, whose commission
    /// is a valid zero amount but which has no rate to show.
    /// </summary>
    private static decimal? SinglePercentageRate(
        IReadOnlySet<CommissionAgreement> agreements, bool hasUncoveredSale)
    {
        if (hasUncoveredSale || agreements.Count != 1)
            return null;
        var agreement = agreements.Single();
        return agreement.CommissionType == CommissionType.Percentage ? agreement.CommissionRate : null;
    }

    /// <summary>
    /// One party's running total while a site's sales are walked (issue #1421), kept as one
    /// <see cref="TermSegmentAccumulator"/> per set of terms it was charged on (issue #1443). It
    /// carries the terms themselves only while they are one set: a party whose own agreement changed
    /// mid-period has no single rate or amount to report, and reports none rather than one of the two
    /// - the segments below are where each amount and its own commission are read.
    ///
    /// <para>Every figure the party reports is the sum of its segments, by construction: one sale
    /// charged by one agreement is added to exactly one segment, so the subtotal and the breakdown
    /// cannot drift apart.</para>
    /// </summary>
    private sealed class SiteCommissionPartyAccumulator
    {
        private readonly Dictionary<CommissionTerms, TermSegmentAccumulator> _segments = [];
        private readonly DateTime _from;
        private readonly DateTime _to;

        /// <param name="paidTo">The party's stored Paid to.</param>
        /// <param name="from">The period's first business date, which a segment is clamped to.</param>
        /// <param name="to">The period's last business date, which a segment is clamped to.</param>
        public SiteCommissionPartyAccumulator(string paidTo, DateTime from, DateTime to)
        {
            PaidTo = SiteCommissionParty.DisplayName(paidTo);
            _from = from;
            _to = to;
        }

        /// <summary>The party's name as it is shown - "Site" for the site itself.</summary>
        public string PaidTo { get; }

        public bool IsSite => string.Equals(PaidTo, SiteCommissionParty.SiteDisplayName, StringComparison.Ordinal);

        public void Add(CommissionAgreement agreement, decimal sale, NayaxPaymentType paymentType)
        {
            var terms = new CommissionTerms(
                agreement.CommissionType, agreement.CommissionRate, agreement.Basis, agreement.AmountPerTransaction);
            if (!_segments.TryGetValue(terms, out var segment))
                _segments[terms] = segment = new TermSegmentAccumulator(terms);
            segment.Add(agreement, sale, paymentType, _from, _to);
        }

        /// <param name="problems">
        /// This party's own gaps and overlaps, or <see langword="null"/> when every one of the
        /// period's sales resolved for it. Another party's problems are deliberately not passed
        /// here: a gap for one party never makes another party's subtotal partial.
        /// </param>
        public SiteCommissionPartyReportRow ToRow(PartyCoverageProblems? problems)
        {
            var segments = _segments.Values
                .Select(segment => segment.ToRow())
                .OrderBy(segment => segment.Ranges[0].From)
                .ThenBy(segment => segment.Ranges[0].To)
                .ToList();
            var isOneSetOfTerms = segments.Count == 1;
            return new SiteCommissionPartyReportRow(
                PaidTo,
                isOneSetOfTerms ? segments[0].CommissionType : null,
                isOneSetOfTerms ? segments[0].CommissionRate : null,
                isOneSetOfTerms ? segments[0].Basis : null,
                isOneSetOfTerms ? segments[0].AmountPerTransaction : null,
                segments.Sum(segment => segment.EligibleSales),
                segments.Sum(segment => segment.ChargedTransactionCount),
                segments.Sum(segment => segment.CommissionDue))
            {
                HasConfigurationGap = problems?.HasConfigurationGap ?? false,
                HasOverlap = problems?.HasOverlap ?? false,
                Segments = segments,
            };
        }
    }

    /// <summary>
    /// One set of commission terms (issue #1443): the type, the rate, the basis and the amount per
    /// transaction, which is what makes two agreements one segment or two.
    /// </summary>
    private readonly record struct CommissionTerms(
        CommissionType Type,
        decimal? Rate,
        CommissionBasis? Basis,
        decimal? Amount);

    /// <summary>
    /// One party's running total for one set of terms (issue #1443), with every stretch of the period
    /// those terms covered - each covering agreement's own effective dates clamped to the report's
    /// period, so a segment never names a date outside the report and never depends on which of those
    /// dates happened to have a sale.
    ///
    /// <para><b>Each covering agreement contributes its own interval</b>, and the earliest start beside
    /// the latest end is deliberately not what a segment reports: a party paid $0.10 on 1-10 December,
    /// $0.20 on 11-20 and $0.10 again on 21-31 would have its $0.10 segment claim the whole month and
    /// say the $0.20 days were charged $0.10 too, and the same span would swallow a gap no agreement
    /// covered. Only <em>contiguous</em> identical terms are merged, because an agreement ended on 15
    /// December with the same amount restarting on the 16th charged one unbroken stretch.</para>
    /// </summary>
    private sealed class TermSegmentAccumulator
    {
        private readonly CommissionTerms _terms;

        /// <summary>
        /// The clamped interval of each agreement that charged these terms, as a set: one agreement
        /// charging a thousand sales is one interval, so what is published describes the terms and not
        /// the trading.
        /// </summary>
        private readonly HashSet<(DateTime From, DateTime To)> _ranges = [];

        public TermSegmentAccumulator(CommissionTerms terms) => _terms = terms;

        private decimal EligibleSales { get; set; }

        private int ChargedTransactionCount { get; set; }

        private decimal CommissionDue { get; set; }

        public void Add(
            CommissionAgreement agreement,
            decimal sale,
            NayaxPaymentType paymentType,
            DateTime periodFrom,
            DateTime periodTo)
        {
            var from = agreement.EffectiveFrom.Date > periodFrom ? agreement.EffectiveFrom.Date : periodFrom;
            var to = agreement.EffectiveTo?.Date is { } end && end < periodTo ? end : periodTo;
            _ranges.Add((from, to));
            EligibleSales += SiteCommissionCalculator.EligibleSales(agreement, sale, paymentType);
            CommissionDue += SiteCommissionCalculator.CommissionAmount(agreement, sale, paymentType);
            if (SiteCommissionCalculator.ChargesTransaction(agreement, sale))
                ChargedTransactionCount++;
        }

        public SiteCommissionTermSegmentReportRow ToRow() =>
            new(_terms.Type, _terms.Rate, _terms.Basis, _terms.Amount, CoveredRanges(),
                EligibleSales, ChargedTransactionCount, CommissionDue);

        /// <summary>
        /// The intervals these terms covered, earliest first, with contiguous and overlapping ones
        /// merged - and only those. A date neither interval covers keeps them apart, so a published
        /// range never claims a date these terms did not charge; which party's coverage had that break
        /// is the party's own gap warning, exactly as it was.
        /// </summary>
        private List<SiteCommissionTermDateRange> CoveredRanges()
        {
            var merged = new List<SiteCommissionTermDateRange>();
            foreach (var (from, to) in _ranges.OrderBy(range => range.From).ThenBy(range => range.To))
            {
                if (merged.Count > 0 && from <= merged[^1].To.AddDays(1))
                {
                    if (to > merged[^1].To)
                        merged[^1] = merged[^1] with { To = to };
                    continue;
                }
                merged.Add(new(from, to));
            }
            return merged;
        }
    }

    /// <summary>
    /// What was unresolved for one party over a site's sales in the period (issue #1421). A party is
    /// recorded here whether or not any of its own agreements resolved, so the site's diagnostics can
    /// name a party that charged nothing at all - which has no breakdown row to be flagged on.
    /// </summary>
    private sealed class PartyCoverageProblems
    {
        public PartyCoverageProblems(string paidTo) => PaidTo = paidTo;

        /// <summary>The party's name as it is shown - "Site" for the site itself.</summary>
        public string PaidTo { get; }

        public bool IsSite => string.Equals(PaidTo, SiteCommissionParty.SiteDisplayName, StringComparison.Ordinal);

        public bool HasConfigurationGap { get; set; }

        public bool HasOverlap { get; set; }
    }
}
