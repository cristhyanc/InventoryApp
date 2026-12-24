using Inventory.Application.Commissions;
using Inventory.Application.Nayax;
using Inventory.Application.Sites;
using Inventory.Domain.FinancialConfiguration;
using InventoryApi.Tests.Application.Time;
using Moq;
using Xunit;

namespace InventoryApi.Tests.Application.Commissions;

/// <summary>
/// Issue #1443: each party of the Commission report is split into <strong>term segments</strong>, so a
/// party whose amount per transaction changed during the period reports the commission owed under each
/// amount instead of one combined figure with no terms at all.
///
/// <para>The invariant these tests exist for is the arithmetic: <strong>a party's own figures are the
/// sum of its segments</strong>, and a party with one set of terms has exactly one segment whose
/// figures are the party's own - so a site paid one agreement reads exactly as it did before.</para>
/// </summary>
public class SiteCommissionTermSegmentTests
{
    private static readonly DateTime From = new(2026, 12, 1);
    private static readonly DateTime To = new(2026, 12, 31);
    private const long SiteId = 50;
    private const long MachineId = 1;
    private const string Jnv = "JNV Vending";

    /// <summary>
    /// The issue's worked example: JNV Vending at $0.10 per transaction until 15 December and $0.20
    /// from 16 December. Ten sales before the change and five after owe $1.00 and $1.00, reported as
    /// one segment each with the dates each amount covered - and $2.00 in total.
    /// </summary>
    [Fact]
    public async Task A_party_whose_amount_changed_mid_period_reports_one_segment_for_each_amount()
    {
        var report = await Handle(
            [
                PerTransaction(1, 0.10m, Jnv, From, new DateTime(2026, 12, 15)),
                PerTransaction(2, 0.20m, Jnv, new DateTime(2026, 12, 16), null),
            ],
            [
                .. Sales(10, new DateTime(2026, 12, 10, 9, 0, 0, DateTimeKind.Utc), 2m),
                .. Sales(5, new DateTime(2026, 12, 20, 9, 0, 0, DateTimeKind.Utc), 2m),
            ]);

        var party = Assert.Single(Assert.Single(report.Rows).Parties);
        Assert.Equal(Jnv, party.PaidTo);
        // The party's own terms stay unreportable - no single amount describes it - exactly as they
        // were before this change.
        Assert.Null(party.CommissionType);
        Assert.Null(party.AmountPerTransaction);
        Assert.Equal(2.00m, party.CommissionDue);

        Assert.Equal(2, party.Segments.Count);
        var first = party.Segments[0];
        Assert.Equal(CommissionType.PerTransaction, first.CommissionType);
        Assert.Equal(0.10m, first.AmountPerTransaction);
        Assert.Null(first.CommissionRate);
        Assert.Null(first.Basis);
        Assert.Equal(From, first.From);
        Assert.Equal(new DateTime(2026, 12, 15), first.To);
        Assert.Equal(10, first.ChargedTransactionCount);
        Assert.Equal(20m, first.EligibleSales);
        Assert.Equal(1.00m, first.CommissionDue);

        var second = party.Segments[1];
        Assert.Equal(0.20m, second.AmountPerTransaction);
        Assert.Equal(new DateTime(2026, 12, 16), second.From);
        Assert.Equal(To, second.To);
        Assert.Equal(5, second.ChargedTransactionCount);
        Assert.Equal(10m, second.EligibleSales);
        Assert.Equal(1.00m, second.CommissionDue);

        // The whole point of the split: the party's figures are the sum of its segments.
        Assert.Equal(party.CommissionDue, party.Segments.Sum(segment => segment.CommissionDue));
        Assert.Equal(party.EligibleSales, party.Segments.Sum(segment => segment.EligibleSales));
        Assert.Equal(party.ChargedTransactionCount, party.Segments.Sum(segment => segment.ChargedTransactionCount));
    }

    /// <summary>
    /// A party that moved from 10% of gross sales to $0.20 per transaction: each segment carries its
    /// own kind of terms, and a percentage segment reports eligible sales with no charged transaction
    /// while the per-transaction one reports the opposite.
    /// </summary>
    [Fact]
    public async Task A_party_that_moved_from_a_percentage_to_an_amount_reports_both_kinds_of_terms()
    {
        var report = await Handle(
            [
                Percentage(1, 0.10m, null, From, new DateTime(2026, 12, 15)),
                PerTransaction(2, 0.20m, null, new DateTime(2026, 12, 16), null),
            ],
            [
                .. Sales(10, new DateTime(2026, 12, 10, 9, 0, 0, DateTimeKind.Utc), 2m),
                .. Sales(10, new DateTime(2026, 12, 20, 9, 0, 0, DateTimeKind.Utc), 2m),
            ]);

        var party = Assert.Single(Assert.Single(report.Rows).Parties);
        Assert.Equal("Site", party.PaidTo);
        Assert.Equal(4.00m, party.CommissionDue);

        var percentage = party.Segments[0];
        Assert.Equal(CommissionType.Percentage, percentage.CommissionType);
        Assert.Equal(0.10m, percentage.CommissionRate);
        Assert.Equal(CommissionBasis.GrossSales, percentage.Basis);
        Assert.Null(percentage.AmountPerTransaction);
        Assert.Equal(20m, percentage.EligibleSales);
        Assert.Equal(0, percentage.ChargedTransactionCount);
        Assert.Equal(2.00m, percentage.CommissionDue);

        var perTransaction = party.Segments[1];
        Assert.Equal(CommissionType.PerTransaction, perTransaction.CommissionType);
        Assert.Equal(0.20m, perTransaction.AmountPerTransaction);
        Assert.Null(perTransaction.CommissionRate);
        Assert.Null(perTransaction.Basis);
        Assert.Equal(10, perTransaction.ChargedTransactionCount);
        Assert.Equal(2.00m, perTransaction.CommissionDue);

        Assert.Equal(party.CommissionDue, party.Segments.Sum(segment => segment.CommissionDue));
    }

    /// <summary>
    /// The regression guard: a party whose terms never changed has exactly one segment, carrying the
    /// party's own figures and terms, and the dates are the period's own - the agreement started
    /// before it and has not ended.
    /// </summary>
    [Fact]
    public async Task A_party_with_one_set_of_terms_has_exactly_one_segment_covering_the_period()
    {
        var report = await Handle(
            [Percentage(1, 0.10m, null, From.AddYears(-1), null)],
            [.. Sales(4, new DateTime(2026, 12, 10, 9, 0, 0, DateTimeKind.Utc), 25m)]);

        var row = Assert.Single(report.Rows);
        Assert.Equal(10m, row.CommissionDue);
        Assert.False(row.UsesMultipleRates);

        var party = Assert.Single(row.Parties);
        Assert.Equal(CommissionType.Percentage, party.CommissionType);
        Assert.Equal(0.10m, party.CommissionRate);
        Assert.Equal(CommissionBasis.GrossSales, party.Basis);

        var segment = Assert.Single(party.Segments);
        Assert.Equal(CommissionType.Percentage, segment.CommissionType);
        Assert.Equal(0.10m, segment.CommissionRate);
        Assert.Equal(CommissionBasis.GrossSales, segment.Basis);
        // Clamped to the period: a segment says which of the period's dates it covers, never a date
        // outside the report.
        Assert.Equal(From, segment.From);
        Assert.Equal(To, segment.To);
        Assert.Equal(party.EligibleSales, segment.EligibleSales);
        Assert.Equal(party.CommissionDue, segment.CommissionDue);
    }

    /// <summary>
    /// Two parties each keep their own segments, and neither party's change shows up in the other's:
    /// the site is paid $0.20 throughout while JNV Vending's amount changes.
    /// </summary>
    [Fact]
    public async Task Each_party_is_segmented_on_its_own_terms()
    {
        var report = await Handle(
            [
                PerTransaction(1, 0.20m, null, From.AddYears(-1), null),
                PerTransaction(2, 0.10m, Jnv, From, new DateTime(2026, 12, 15)),
                PerTransaction(3, 0.15m, Jnv, new DateTime(2026, 12, 16), null),
            ],
            [
                .. Sales(10, new DateTime(2026, 12, 10, 9, 0, 0, DateTimeKind.Utc), 2m),
                .. Sales(10, new DateTime(2026, 12, 20, 9, 0, 0, DateTimeKind.Utc), 2m),
            ]);

        var row = Assert.Single(report.Rows);
        var site = Assert.Single(row.Parties, party => party.PaidTo == "Site");
        var jnv = Assert.Single(row.Parties, party => party.PaidTo == Jnv);

        Assert.Equal(0.20m, Assert.Single(site.Segments).AmountPerTransaction);
        Assert.Equal(4.00m, site.CommissionDue);
        Assert.Equal([0.10m, 0.15m], jnv.Segments.Select(segment => segment.AmountPerTransaction));
        Assert.Equal(2.50m, jnv.CommissionDue);
        Assert.Equal(jnv.CommissionDue, jnv.Segments.Sum(segment => segment.CommissionDue));
        Assert.Equal(6.50m, row.CommissionDue);
        Assert.Equal(row.CommissionDue, row.Parties.Sum(party => party.CommissionDue));
    }

    private static CommissionAgreement PerTransaction(
        int id, decimal amount, string? paidTo, DateTime from, DateTime? to) =>
        new(id, SiteId, from, to, null, CommissionFrequency.Monthly, null, 14, from, from,
            CommissionType.PerTransaction, amount, SiteCommissionParty.Normalize(paidTo));

    private static CommissionAgreement Percentage(
        int id, decimal rate, string? paidTo, DateTime from, DateTime? to) =>
        new(id, SiteId, from, to, rate, CommissionFrequency.Monthly, CommissionBasis.GrossSales, 14, from, from,
            CommissionType.Percentage, null, SiteCommissionParty.Normalize(paidTo));

    private static IEnumerable<SiteCommissionSaleFact> Sales(int count, DateTime instantUtc, decimal value) =>
        Enumerable.Range(0, count)
            .Select(_ => new SiteCommissionSaleFact(MachineId, instantUtc, value, "Credit Card", "Water"));

    private static Task<SiteCommissionReport> Handle(
        IReadOnlyList<CommissionAgreement> agreements,
        IReadOnlyList<SiteCommissionSaleFact> sales)
    {
        var fleet = new Mock<INayaxLynxClient>();
        fleet.Setup(client => client.GetMachinesAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync([new NayaxMachine { MachineID = MachineId, MachineName = "Machine A", CustomerID = SiteId }]);

        var store = new Mock<ISiteCommissionStore>();
        store.Setup(x => x.GetCompletedSalesAsync(
                It.IsAny<IReadOnlyCollection<long>>(), It.IsAny<DateTime>(), It.IsAny<DateTime>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(sales);
        store.Setup(x => x.GetAgreementsAsync(It.IsAny<long?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(agreements);

        var names = new Mock<ISiteNameResolver>();
        names.Setup(x => x.Resolve(It.IsAny<IReadOnlyList<NayaxMachine>>(), It.IsAny<long>())).Returns("Site 50");

        // The identity calendar: a sale's business date is its UTC date here, because these tests are
        // about which terms charged it, not about which business day it fell on.
        return new GetSiteCommissionReport(fleet.Object, store.Object, names.Object, new FakeBusinessCalendar(From))
            .Handle(From, To, null, CancellationToken.None);
    }
}
