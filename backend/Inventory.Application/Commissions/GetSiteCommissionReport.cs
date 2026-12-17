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
            // agreement - are "multiple rates" exactly as two percentages always were.
            var effectiveTerms = new HashSet<(CommissionType Type, decimal? Rate, decimal? Amount)>();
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

                    CommissionAgreement? agreement;
                    try
                    {
                        // Resolved by the sale's own business date (issue #1252): an agreement that
                        // starts at business-day midnight covers the 00:01 sale and not the 23:59
                        // one, which comparing the stored UTC instant's date could not express.
                        agreement = EffectiveFinancialConfiguration.ResolveAgreement(
                            siteAgreements, site.Key,
                            _businessCalendar.ToBusinessDate(sale.MachineAuthorizationTime));
                    }
                    catch (InvalidOperationException)
                    {
                        dataQuality.Add("Overlapping commission agreements cover one or more sales.");
                        hasOverlap = true;
                        machineHasOverlap = true;
                        machineHasUncoveredSale = true;
                        continue;
                    }
                    if (agreement is null)
                    {
                        machineHasUncoveredSale = true;
                        if (siteAgreements.Count > 0)
                        {
                            dataQuality.Add("Commission agreements exist but do not cover one or more sales.");
                            hasConfigurationGap = true;
                            machineHasConfigurationGap = true;
                        }
                        continue;
                    }
                    machineAgreements.Add(agreement);
                    effectiveTerms.Add((agreement.CommissionType, agreement.CommissionRate, agreement.AmountPerTransaction));
                    machineEligible += SiteCommissionCalculator.EligibleSales(
                        agreement, sale.SettlementValue, paymentType);
                    machineDue += SiteCommissionCalculator.CommissionAmount(
                        agreement, sale.SettlementValue, paymentType);
                    if (SiteCommissionCalculator.ChargesTransaction(agreement, sale.SettlementValue))
                        machineChargedTransactions++;
                }
                var machine = site.First(item => item.MachineID == machineSales.Key);
                machineRows.Add(new(machine.MachineID, machine.MachineName ?? $"Machine {machine.MachineID}",
                    machineSales.Count(), machineGross, machineCard, machineCash, machineEligible, machineDue,
                    !machineHasConfigurationGap && !machineHasOverlap, machineHasConfigurationGap, machineHasOverlap)
                {
                    ChargedTransactionCount = machineChargedTransactions,
                    SinglePercentageRate = SinglePercentageRate(
                        machineAgreements, machineHasUncoveredSale, siteAgreements.Count),
                });
                gross += machineGross;
                card += machineCard;
                cash += machineCash;
                eligible += machineEligible;
                due += machineDue;
                chargedTransactions += machineChargedTransactions;
            }

            var current = siteAgreements.LastOrDefault(agreement => agreement.EffectiveFrom <= to)
                ?? siteAgreements.LastOrDefault();
            if (effectiveTerms.Count > 1)
                dataQuality.Add("Multiple commission rates or amounts per transaction were used in this period; the displayed rate or amount is representative.");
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
            };
            rows.Add(row);
        }

        return new SiteCommissionReport(from, to, rows.OrderBy(row => row.SiteName).ToList());
    }

    /// <summary>
    /// The machine's rate for Machine Profitability's <c>CommissionPercent</c> (issue #1420): the
    /// rate only when one percentage agreement charged every one of its sales; 0 when its site has
    /// no agreement at all (a valid zero, as before); otherwise <see langword="null"/>.
    /// </summary>
    private static decimal? SinglePercentageRate(
        IReadOnlySet<CommissionAgreement> agreements, bool hasUncoveredSale, int siteAgreementCount)
    {
        if (siteAgreementCount == 0)
            return 0m;
        if (hasUncoveredSale || agreements.Count != 1)
            return null;
        var agreement = agreements.Single();
        return agreement.CommissionType == CommissionType.Percentage ? agreement.CommissionRate : null;
    }
}
