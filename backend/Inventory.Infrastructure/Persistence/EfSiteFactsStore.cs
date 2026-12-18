using Inventory.Application.Sites;
using Inventory.Domain.FinancialConfiguration;
using Inventory.Domain.NayaxSqs;
using Inventory.Domain.Sites;
using Inventory.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace Inventory.Infrastructure.Persistence;

/// <summary>
/// The EF Core implementation of <see cref="ISiteFactsStore"/>. It lives in Inventory.Infrastructure
/// beside the <see cref="AppDbContext"/> and the persistence models it depends on, which moved there
/// in issue #307; this adapter followed them in issue #309 (Persistence 8/8 of #153). It applies the
/// Domain-owned financial rules through its Application port (see <c>docs/architecture.md</c>).
/// </summary>
public sealed class EfSiteFactsStore : ISiteFactsStore
{
    private readonly AppDbContext _db;

    public EfSiteFactsStore(AppDbContext db)
    {
        _db = db;
    }

    public async Task<IReadOnlyList<SiteProductActivityFact>> GetProductActivityAsync(CancellationToken cancellationToken) =>
        await _db.Products.AsNoTracking()
            .Select(product => new SiteProductActivityFact(product.Id, product.IsActive))
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<SiteCompletedSaleFact>> GetRecentCompletedSalesAsync(
        IReadOnlyCollection<long> machineIds, DateTime fromUtc, CancellationToken cancellationToken)
    {
        // Inclusive at the lower bound (issue #1012): the caller derives it from the first instant
        // of the earliest period it publishes, and a sale authorized at exactly a period's start is
        // inside that period.
        var sales = await _db.NayaxSales.AsNoTracking()
            .Where(sale => machineIds.Contains(sale.MachineID) && sale.MachineAuthorizationTime >= fromUtc)
            .ToListAsync(cancellationToken);

        return sales
            .Where(sale => NayaxSaleCountingPolicy.IsCountedSale(sale.TransactionStatusId, sale.SqsVerification))
            .Select(sale => new SiteCompletedSaleFact(sale.MachineID, sale.SettlementValue, sale.MachineAuthorizationTime))
            .ToList();
    }

    public async Task<IReadOnlyDictionary<long, SiteProductCostBasis>> GetProductCostBasisAsync(CancellationToken cancellationToken) =>
        await _db.Products.AsNoTracking()
            .ToDictionaryAsync(
                product => product.Id,
                product => new SiteProductCostBasis(product.Name, product.AverageUnitCost, product.AverageUnitCost > 0m),
                cancellationToken);

    public async Task<SiteCardCommissionResolution> ResolveCardCommissionAsync(
        long siteId, DateTime asOfDate, IReadOnlyCollection<decimal> candidateRetailPrices, CancellationToken cancellationToken)
    {
        var agreementEntities = await _db.SiteCommissionAgreements.AsNoTracking()
            .Where(agreement => agreement.SiteId == siteId)
            .ToListAsync(cancellationToken);
        var agreements = agreementEntities.Select(agreement => agreement.ToDomain()).ToList();

        // Every agreement covering the date, one per party (issue #1421): the estimate subtracts the
        // sum of what they charge, exactly as the commission report totals it, and an overlap or a
        // gap still leaves the configuration unavailable rather than silently picking one.
        var coverage = EffectiveFinancialConfiguration.ResolveCoverage(agreements, siteId, asOfDate);

        if (coverage.IsIncomplete)
            return new SiteCardCommissionResolution(true, new Dictionary<decimal, decimal>());

        if (coverage.Agreements.Count == 0)
            return new SiteCardCommissionResolution(false, new Dictionary<decimal, decimal>());

        var covering = coverage.Agreements;
        return new SiteCardCommissionResolution(
            false,
            candidateRetailPrices.ToDictionary(
                price => price,
                price => SiteCommissionCalculator.CommissionAmount(covering, price, NayaxPaymentType.Card)));
    }

    public async Task<decimal?> ResolveEffectiveFeeExGstAsync(DateTime asOfDate, CancellationToken cancellationToken)
    {
        var rates = await _db.NayaxProcessingFeeRates.AsNoTracking()
            .Where(rate => rate.EffectiveFrom <= asOfDate)
            .OrderBy(rate => rate.EffectiveFrom)
            .Select(rate => new EffectiveNayaxFeeRate(rate.EffectiveFrom, rate.FeeExGst))
            .ToListAsync(cancellationToken);

        return EffectiveFinancialConfiguration.ResolveNayaxFeeRate(rates, asOfDate)?.FeeExGst;
    }
}
