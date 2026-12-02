using System.Text.Json;
using Inventory.Application.Reporting.Bookkeeping;
using Inventory.Application.Reporting.Daily;
using Inventory.Application.Reporting.Dashboard;
using Inventory.Application.Reporting.Gst;
using Inventory.Application.Reporting.MachineProfitability;
using Inventory.Application.Reporting.Reconciliation;
using Inventory.Application.Reporting.Shared;
using Inventory.Application.Reporting.Transactions;
using Xunit;

namespace InventoryApi.Tests.DTOs;

/// <summary>
/// Locks the wire contract of representative reporting endpoints (bookkeeping, dashboard, a
/// profitability report, transactions, and reconciliation) after moving their contracts from
/// <c>InventoryApi.DTOs.ReportingDtos</c> into <c>Inventory.Application.Reporting.&lt;Feature&gt;</c>
/// namespaces (issue #66). The API controller returns these application types directly, so their
/// serialized shape under <see cref="JsonSerializerDefaults.Web"/> (the defaults <c>AddControllers()</c>
/// configures) is the actual public response. Nothing here changes property names, nullability, or
/// financial meaning; it only proves the move preserved them.
/// </summary>
public class ReportingContractJsonSerializationTests
{
    private static readonly JsonSerializerOptions WebDefaults = new(JsonSerializerDefaults.Web);

    private static IEnumerable<string> PropertyNames(string json)
    {
        using var document = JsonDocument.Parse(json);
        return document.RootElement.EnumerateObject().Select(p => p.Name).ToArray();
    }

    [Fact]
    public void Bookkeeping_report_serializes_expected_properties_and_preserves_null_cogs_and_profit()
    {
        var dataQuality = new ReportingDataQualityDto();
        var report = new BookkeepingReportDto(
            new DateTime(2026, 7, 1), new DateTime(2026, 7, 31), "2026-27",
            Sales: 1000m, CostOfGoods: null, GrossProfit: null,
            Fees: 20m, NetSettlement: 980m, GstOnSales: 90.91m, GstOnFees: 2m,
            DataQuality: dataQuality);

        var json = JsonSerializer.Serialize(report, WebDefaults);

        Assert.Equal(
            new[]
            {
                "from", "to", "financialYear", "sales", "costOfGoods", "grossProfit", "fees", "netSettlement",
                "gstOnSales", "gstOnFees", "dataQuality", "siteCommission", "netProfit", "netMarginPercent",
                "nayaxFeesExGst", "nayaxFeesIncludingGst", "deliveryCosts", "packageCosts", "otherOperatingExpenses",
                "cardSales", "cashSales", "cardTransactionCount", "cashTransactionCount", "nayaxProcessingRate",
                "pendingTransactionCount", "refundedTransactionCount", "declinedOrCancelledTransactionCount",
                "unknownStatusTransactionCount", "missingStatusTransactionCount",
                // Added by issue #804, additively: the completed-transaction count behind the
                // sales total and the average sale over it.
                "transactionCount", "averageSale",
                // Added by issue #1255, additively: the sales GST on sales was taken from, the
                // GST-free sales that bear none, and the part of the taxable total that is taxable
                // only because those products have no GST rule yet. `sales` above keeps its own
                // name, type and meaning: it is still every completed sale of the period.
                "taxableSales", "gstFreeSales", "noGstRuleSales",
                // Added by issue #805, additively: the calculated expectation, the imported actual,
                // the signed difference between them and the status/tolerance they were decided
                // with. `netSettlement` above keeps its own name, type and meaning.
                "expectedReimbursement", "actualReimbursement", "reimbursementDifference",
                "isReconciled", "reconciliationStatus",
                "reconciliationTolerance",
                // Added by issue #1253, additively: the payout periods the actual reimbursement is
                // made of, the payouts the requested range only partly overlaps (part of no total),
                // and whether `netSettlement` above is this report's own estimate. In the same
                // release `actualReimbursement` and `reimbursementDifference` became nullable, so a
                // range with no payout wholly inside it reports `null` - "Not available" - instead
                // of a zero no settlement ever paid.
                "reimbursementPeriods", "partlyCoveredReimbursements", "isNetSettlementEstimated",
                "partialCostOfGoods", "isCogsComplete", "uncostedTransactionCount",
                "uncostedSalesAmount", "structuredOperatingExpenses", "operatingExpenseGst",
                "operatingExpensesByCategory", "directProfit", "directMarginPercent", "nayaxProcessingFees",
                "providerAvailability",
            },
            PropertyNames(json));

        using var document = JsonDocument.Parse(json);
        Assert.Equal(JsonValueKind.Null, document.RootElement.GetProperty("costOfGoods").ValueKind);
        Assert.Equal(JsonValueKind.Null, document.RootElement.GetProperty("grossProfit").ValueKind);
        Assert.Equal(1000m, document.RootElement.GetProperty("sales").GetDecimal());

        // The availability block (issue #730) is a nested object with a named state per figure
        // family, and the state travels as its name rather than an enum number so a renumbered
        // enum cannot silently change what a stored response meant.
        var availability = document.RootElement.GetProperty("providerAvailability");
        Assert.Equal(["sales", "fees", "combined"], availability.EnumerateObject().Select(p => p.Name));
        Assert.Equal(["state", "asOfUtc", "isComplete"],
            availability.GetProperty("sales").EnumerateObject().Select(p => p.Name));
        Assert.Equal(JsonValueKind.String, availability.GetProperty("sales").GetProperty("state").ValueKind);
    }

    [Fact]
    public void Gst_report_serializes_expected_properties_and_preserves_the_wire_shape()
    {
        var report = new GstAccountingAidDto(
            new DateTime(2026, 7, 1), new DateTime(2026, 7, 31),
            TaxableSales: 909.09m, GstOnSales: 90.91m, TaxableFees: 20m, GstOnFees: 2m, NetGst: 88.91m,
            DataQuality: new ReportingDataQualityDto());

        var json = JsonSerializer.Serialize(report, WebDefaults);

        Assert.Equal(
            new[]
            {
                "from", "to", "taxableSales", "gstOnSales", "taxableFees", "gstOnFees", "netGst",
                "dataQuality", "gstFreeSales", "inventoryPurchaseGst",
                // Added by issue #1255, additively: the GST-inclusive part of taxable sales that is
                // taxable only because those products have no GST rule. `gstFreeSales` above was a
                // reserved, always-zero contract field that the same issue populates.
                "noGstRuleSales",
                "operatingExpenseGst",
                "purchaseLineGst", "purchaseChargeGst", "purchaseUnresolvedComponentCount",
                "purchaseUnresolvedAmount", "purchaseGstIncomplete",
                "providerAvailability", "netGstAvailability",
            },
            PropertyNames(json));

        using var document = JsonDocument.Parse(json);
        Assert.Equal(909.09m, document.RootElement.GetProperty("taxableSales").GetDecimal());
        Assert.Equal(88.91m, document.RootElement.GetProperty("netGst").GetDecimal());
        Assert.Equal(0m, document.RootElement.GetProperty("inventoryPurchaseGst").GetDecimal());
        Assert.False(document.RootElement.GetProperty("purchaseGstIncomplete").GetBoolean());
    }

    [Fact]
    public void Dashboard_report_serializes_expected_properties_and_preserves_null_cogs_and_profit()
    {
        var report = new DashboardReportDto(
            new DateTime(2026, 7, 1), new DateTime(2026, 7, 31), Sales: 500m, GrossProfit: null,
            Transactions: 10, Quantity: 25m, MachineCount: 2, ProductCount: 5, UnmappedProductCount: 0,
            DataQuality: new ReportingDataQualityDto());

        var json = JsonSerializer.Serialize(report, WebDefaults);

        Assert.Equal(
            new[]
            {
                "from", "to", "sales", "grossProfit", "transactions", "quantity", "machineCount", "productCount",
                "unmappedProductCount", "dataQuality", "nayaxFees", "netReimbursement", "siteCommission",
                "netProfit", "netMarginPercent", "nayaxFeesExGst", "deliveryCosts", "packageCosts",
                "otherOperatingExpenses", "cardSales", "cashSales", "cardTransactionCount", "cashTransactionCount",
                "structuredOperatingExpenses", "operatingExpenseGst", "totalSales", "costOfGoodsSold",
                "partialCostOfGoods", "isCogsComplete", "uncostedTransactionCount", "uncostedSalesAmount",
                "averageSale", "grossMarginPercent", "nayaxFeesIncludingGst", "expectedReimbursement",
                "actualReimbursement", "reimbursementDifference", "isReconciled", "reconciliationStatus",
                "reconciliationTolerance", "adjustmentsSupported", "directProfit", "directMarginPercent",
                "nayaxProcessingFees",
                // Issue #731: the states the bookkeeping report decided, republished beside the
                // figures they govern.
                "providerAvailability",
            },
            PropertyNames(json));

        using var document = JsonDocument.Parse(json);
        Assert.Equal(JsonValueKind.Null, document.RootElement.GetProperty("grossProfit").ValueKind);
        Assert.Equal(JsonValueKind.Null, document.RootElement.GetProperty("costOfGoodsSold").ValueKind);
        Assert.Equal(50m, document.RootElement.GetProperty("averageSale").GetDecimal());
    }

    [Fact]
    public void Machine_profitability_row_serializes_expected_properties_and_preserves_null_cogs_and_profit()
    {
        var row = new MachineProfitabilityRowDto(
            MachineId: 1, MachineName: "Machine A", Sales: 100m, Quantity: 3m,
            CostOfGoods: null, GrossProfit: null, MarginPercent: null, TransactionCount: 3);

        var json = JsonSerializer.Serialize(row, WebDefaults);

        Assert.Equal(
            new[]
            {
                "machineId", "machineName", "sales", "quantity", "costOfGoods", "grossProfit", "marginPercent",
                "transactionCount", "siteCommission", "directProfit", "directMarginPercent", "commissionPercent",
                "cardSales", "cashSales", "partialCostOfGoods", "isCogsComplete", "uncostedTransactionCount",
                "uncostedSalesAmount", "directOperatingExpenses", "nayaxProcessingFees",
            },
            PropertyNames(json));

        using var document = JsonDocument.Parse(json);
        Assert.Equal(JsonValueKind.Null, document.RootElement.GetProperty("costOfGoods").ValueKind);
        Assert.Equal(JsonValueKind.Null, document.RootElement.GetProperty("grossProfit").ValueKind);
        Assert.Equal(JsonValueKind.Null, document.RootElement.GetProperty("marginPercent").ValueKind);
    }

    [Fact]
    public void Transaction_sales_report_serializes_filter_options_and_rows_without_flattening_cost_fields()
    {
        var row = new TransactionSalesRowDto(
            TransactionDate: new DateTime(2026, 7, 5), TransactionId: 42, MachineId: 1, MachineName: "Machine A",
            SiteId: null, SiteName: null, ProductId: null, ProductName: "Cola",
            PaymentType: "card", RawPaymentMethod: "Card", Sale: 3.5m,
            NayaxProductCostPrice: null, UnitCostAtSale: null, CostOfGoods: null,
            CostingStatus: "Uncosted", CostSource: "None",
            GrossProfit: null, GrossMarginPercent: null, DirectProfit: null, DirectMarginPercent: null,
            FeeExGst: null, FeeGst: null, FeeIncGst: null, FeeSource: "None",
            CommissionRate: null, CommissionBasis: null, CommissionAmount: null,
            TransactionStatusId: 12, TransactionStatus: "Completed", IsCompleted: true);
        var totals = new TransactionSalesTotalsDto(
            TransactionCount: 1, CompletedTransactionCount: 1, Sales: 3.5m, CardSales: 3.5m, CashSales: 0m,
            CostedCompletedTransactionCount: 0, UncostedCompletedTransactionCount: 1, IsCogsComplete: false,
            CostOfGoods: null, PartialCostOfGoods: 0m, GrossProfit: null, GrossMarginPercent: null,
            DirectProfit: null, DirectMarginPercent: null, PartialGrossProfit: null, PartialDirectProfit: null,
            EstimatedFeeExGst: 0m, EstimatedFeeGst: 0m, EstimatedFeeIncGst: 0m, CommissionAmount: 0m);
        var filterOptions = new TransactionSalesFilterOptionsDto(
            Sites: new[] { new TransactionSalesFilterOptionDto(1, "Site A") },
            Products: new[] { new TransactionSalesFilterOptionDto(2, "Cola") });
        var report = new TransactionSalesReportDto(
            new DateTime(2026, 7, 1), new DateTime(2026, 7, 31), new[] { row }, totals,
            new ReportingDataQualityDto(), Page: 1, PageSize: 50, TotalCount: 1, FilterOptions: filterOptions);

        var json = JsonSerializer.Serialize(report, WebDefaults);

        Assert.Equal(
            new[]
            {
                "from", "to", "rows", "totals", "dataQuality", "page", "pageSize", "totalCount", "filterOptions",
                // Issue #731: one state, because every figure here comes from the stored sales
                // themselves and nothing in this report comes from a settlement import.
                "salesAvailability",
            },
            PropertyNames(json));

        using var document = JsonDocument.Parse(json);
        var jsonRow = document.RootElement.GetProperty("rows")[0];
        Assert.Equal(JsonValueKind.Null, jsonRow.GetProperty("costOfGoods").ValueKind);
        Assert.Equal(JsonValueKind.Null, jsonRow.GetProperty("grossProfit").ValueKind);
        Assert.Equal("Uncosted", jsonRow.GetProperty("costingStatus").GetString());
        var jsonFilterOptions = document.RootElement.GetProperty("filterOptions");
        Assert.Equal("Site A", jsonFilterOptions.GetProperty("sites")[0].GetProperty("name").GetString());
        Assert.Equal("Cola", jsonFilterOptions.GetProperty("products")[0].GetProperty("name").GetString());
    }

    [Fact]
    public void Daily_report_row_serializes_the_additive_row_level_fee_gst_field_alongside_the_existing_fee_fields()
    {
        var row = new DailyReportRowDto(
            new DateTime(2026, 7, 1), Sales: 100m, Quantity: 5m, CostOfGoods: 40m, GrossProfit: 60m, TransactionCount: 10,
            NayaxFeesExGst: 4m, NayaxFeesIncludingGst: 4.4m, NayaxFeesGst: 0.4m);

        var json = JsonSerializer.Serialize(row, WebDefaults);

        Assert.Equal(
            new[]
            {
                "date", "sales", "quantity", "costOfGoods", "grossProfit", "transactionCount", "grossSales",
                "cardSales", "cashSales", "averageSale", "isCogsComplete", "uncostedTransactionCount",
                "uncostedSalesAmount", "grossMarginPercent", "nayaxFeesExGst", "nayaxFeesIncludingGst",
                "nayaxFeesGst", "importedReimbursement", "netReimbursement", "isReconciled", "reconciliationStatus",
                "completedTransactionCount", "pendingTransactionCount", "declinedOrCancelledTransactionCount",
                "refundedTransactionCount", "unknownStatusTransactionCount", "nayaxFeeSource", "excludedByReviewTransactionCount",
                "partialCostOfGoods", "expectedReimbursement", "reimbursementDifference",
            },
            PropertyNames(json));

        using var document = JsonDocument.Parse(json);
        Assert.Equal(4m, document.RootElement.GetProperty("nayaxFeesExGst").GetDecimal());
        Assert.Equal(4.4m, document.RootElement.GetProperty("nayaxFeesIncludingGst").GetDecimal());
        Assert.Equal(0.4m, document.RootElement.GetProperty("nayaxFeesGst").GetDecimal());
    }

    [Fact]
    public void Reconciliation_report_serializes_computed_defaults_and_nested_period_rows()
    {
        var report = new ReconciliationReportDto(
            new DateTime(2026, 7, 1), new DateTime(2026, 7, 31), NayaxSales: 1000m, ImportedReimbursement: 950m,
            Difference: 50m, Tolerance: 0.01m, IsMatch: false, DataQuality: new ReportingDataQualityDto());

        var json = JsonSerializer.Serialize(report, WebDefaults);

        using var document = JsonDocument.Parse(json);
        Assert.Equal("Mismatch", document.RootElement.GetProperty("grossStatus").GetString());
        Assert.Equal("Mismatch", document.RootElement.GetProperty("status").GetString());
        Assert.Equal("Pending", document.RootElement.GetProperty("settlementStatus").GetString());
        Assert.Equal(JsonValueKind.Array, document.RootElement.GetProperty("periodRows").ValueKind);
        Assert.Empty(document.RootElement.GetProperty("periodRows").EnumerateArray());
        Assert.Equal(JsonValueKind.Null, document.RootElement.GetProperty("totals").ValueKind);
        Assert.Equal(1000m, document.RootElement.GetProperty("totalVendingSales").GetDecimal());
        Assert.Equal(950m, document.RootElement.GetProperty("nayaxReportedGrossCardSales").GetDecimal());
    }
}
