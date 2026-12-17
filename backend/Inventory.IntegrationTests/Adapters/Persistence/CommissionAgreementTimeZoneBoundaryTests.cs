using Inventory.Application.Commissions;
using Inventory.Application.Machines;
using Inventory.Application.Nayax;
using Inventory.Application.Reporting.Transactions;
using Inventory.Application.Time;
using Inventory.Domain.FinancialConfiguration;
using Inventory.Infrastructure.Data;
using Inventory.Infrastructure.Models;
using Inventory.Infrastructure.Persistence;
using Inventory.Infrastructure.Reporting.Persistence;
using Inventory.Infrastructure.Sites;
using Inventory.Infrastructure.Time;
using InventoryApi.Tests.Application.Time;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Moq;
using Xunit;

namespace InventoryApi.Tests.Adapters.Persistence;

/// <summary>
/// Issue #1420 (on issue #1252's rule): a site commission agreement is resolved by each sale's
/// <em>business</em> date, by every consumer. AGENTS.md requires timezone behaviour to be proven in two
/// zones across each one's daylight-saving transitions, so the machine dashboard, the Commission report
/// and the Transactions report are asked here - over one synthetic SQLite fixture and the production
/// <see cref="ZonedBusinessCalendar"/> - about an agreement that changes at local midnight on the day
/// each zone's clocks change:
///
/// <list type="bullet">
/// <item><c>Australia/Sydney</c> (UTC+10/+11): daylight saving ends on Sunday 5 April 2026 and starts
/// on Sunday 4 October 2026. A sale just after local midnight is on the <em>previous</em> UTC date.</item>
/// <item><c>America/Los_Angeles</c> (UTC-8/-7): daylight saving starts on Sunday 8 March 2026 and ends
/// on Sunday 1 November 2026. A sale just before local midnight is on the <em>next</em> UTC date.</item>
/// </list>
///
/// <para>On each transition day the old agreement ends the day before and the new one starts that
/// day. A sale at 23:30 local the evening before belongs to the old agreement; sales at 00:30 and at
/// 03:30 local (after the clocks have moved) belong to the new one. All three consumers must charge
/// each sale the same agreement, and must agree about coverage when the old agreement is missing.</para>
/// </summary>
public class CommissionAgreementTimeZoneBoundaryTests
{
    private const long MachineId = 10;
    private const long SiteId = 91;
    private const decimal SaleValue = 6m;
    private const decimal SaleCost = 1m;

    public static TheoryData<string, DateTime, CommissionType, decimal, CommissionType, decimal> Transitions()
    {
        var data = new TheoryData<string, DateTime, CommissionType, decimal, CommissionType, decimal>();
        foreach (var (zone, day) in TransitionDays)
        {
            data.Add(zone, day, CommissionType.Percentage, 0.10m, CommissionType.PerTransaction, 0.30m);
            data.Add(zone, day, CommissionType.PerTransaction, 0.30m, CommissionType.Percentage, 0.10m);
            data.Add(zone, day, CommissionType.PerTransaction, 0.20m, CommissionType.PerTransaction, 0.30m);
        }
        return data;
    }

    public static TheoryData<string, DateTime> TransitionDaysData()
    {
        var data = new TheoryData<string, DateTime>();
        foreach (var (zone, day) in TransitionDays)
            data.Add(zone, day);
        return data;
    }

    private static readonly (string Zone, DateTime Day)[] TransitionDays =
    [
        ("Australia/Sydney", new DateTime(2026, 4, 5)),
        ("Australia/Sydney", new DateTime(2026, 10, 4)),
        ("America/Los_Angeles", new DateTime(2026, 3, 8)),
        ("America/Los_Angeles", new DateTime(2026, 11, 1)),
    ];

    [Theory]
    [MemberData(nameof(Transitions))]
    public async Task Every_consumer_charges_each_sale_the_agreement_of_its_local_business_date(
        string zone, DateTime transitionDay, CommissionType oldType, decimal oldTerm, CommissionType newType, decimal newTerm)
    {
        var timeZone = BusinessTimeZones.Resolve(zone);
        var eveningBefore = Local(timeZone, transitionDay.AddDays(-1), 23, 30);
        var justAfterMidnight = Local(timeZone, transitionDay, 0, 30);
        var afterTheClocksMoved = Local(timeZone, transitionDay, 3, 30);
        AssertTheBoundaryCrossesAUtcDate(zone, timeZone, eveningBefore, justAfterMidnight);

        await using var connection = await CreateSqliteAsync();
        await SeedAsync(connection,
            [Agreement(oldType, oldTerm, new DateTime(2025, 1, 1), transitionDay.AddDays(-1)), Agreement(newType, newTerm, transitionDay, null)],
            eveningBefore, justAfterMidnight, afterTheClocksMoved);

        var oldCommission = Commission(oldType, oldTerm);
        var newCommission = Commission(newType, newTerm);
        var scenario = $"{zone} {transitionDay:yyyy-MM-dd} {oldType} {oldTerm} -> {newType} {newTerm}";

        var answers = await AnswersAsync(connection, timeZone, transitionDay);

        // The evening before: the old agreement, in both reports.
        Assert.True(oldCommission == answers.Before.CommissionDue, $"{scenario}: Commission report owed {answers.Before.CommissionDue} the evening before.");
        Assert.True(answers.Before.TransactionAmounts.SequenceEqual([oldCommission]),
            $"{scenario}: Transactions charged {string.Join(",", answers.Before.TransactionAmounts)} the evening before.");
        // The transition day: the new agreement for both sales, before and after the clocks moved.
        Assert.True(2 * newCommission == answers.On.CommissionDue, $"{scenario}: Commission report owed {answers.On.CommissionDue} on the day.");
        Assert.True(answers.On.TransactionAmounts.SequenceEqual([newCommission, newCommission]),
            $"{scenario}: Transactions charged {string.Join(",", answers.On.TransactionAmounts)} on the day.");

        // The dashboard, read at 04:00 local on the transition day: today holds the two sales of the
        // day; this week (Monday to Sunday) holds those and the evening before.
        var dashboard = answers.Dashboard;
        Assert.False(dashboard.Today.ProfitInputs.ResolutionUnavailable, scenario);
        Assert.True(2 * (SaleValue - SaleCost - newCommission) == dashboard.Today.ProfitInputs.NetSalesBeforeFees,
            $"{scenario}: the dashboard netted {dashboard.Today.ProfitInputs.NetSalesBeforeFees} today.");
        Assert.False(dashboard.CurrentWeek.ProfitInputs.ResolutionUnavailable, scenario);
        Assert.True(
            SaleValue - SaleCost - oldCommission + 2 * (SaleValue - SaleCost - newCommission) == dashboard.CurrentWeek.ProfitInputs.NetSalesBeforeFees,
            $"{scenario}: the dashboard netted {dashboard.CurrentWeek.ProfitInputs.NetSalesBeforeFees} this week.");

        // Both agreements together cover every sale: no consumer reports a gap or an overlap.
        Assert.False(dashboard.StatusInputs.SiteCommissionCoverageAmbiguousOrMissing, scenario);
        foreach (var day in new[] { answers.Before, answers.On })
        {
            Assert.False(day.HasConfigurationGap, scenario);
            Assert.False(day.HasOverlap, scenario);
        }
    }

    /// <summary>
    /// Only the new agreement exists, starting on the transition day: the sale the evening before is
    /// uncovered and the two on the day are covered - which every consumer must say alike, although
    /// the uncovered sale and a covered one share a UTC date.
    /// </summary>
    [Theory]
    [MemberData(nameof(TransitionDaysData))]
    public async Task Every_consumer_agrees_which_sale_an_agreement_starting_at_local_midnight_covers(string zone, DateTime transitionDay)
    {
        var timeZone = BusinessTimeZones.Resolve(zone);
        var eveningBefore = Local(timeZone, transitionDay.AddDays(-1), 23, 30);
        var justAfterMidnight = Local(timeZone, transitionDay, 0, 30);
        var afterTheClocksMoved = Local(timeZone, transitionDay, 3, 30);
        AssertTheBoundaryCrossesAUtcDate(zone, timeZone, eveningBefore, justAfterMidnight);

        await using var connection = await CreateSqliteAsync();
        await SeedAsync(connection,
            [Agreement(CommissionType.PerTransaction, 0.30m, transitionDay, null)],
            eveningBefore, justAfterMidnight, afterTheClocksMoved);
        var scenario = $"{zone} {transitionDay:yyyy-MM-dd}";

        var answers = await AnswersAsync(connection, timeZone, transitionDay);

        Assert.True(answers.Before.HasConfigurationGap, $"{scenario}: the Commission report found no gap the evening before.");
        Assert.True(answers.Before.TransactionAmounts.SequenceEqual([(decimal?)null]),
            $"{scenario}: Transactions charged {string.Join(",", answers.Before.TransactionAmounts)} the evening before.");
        Assert.False(answers.On.HasConfigurationGap, $"{scenario}: the Commission report found a gap on the day.");
        Assert.Equal(0.60m, answers.On.CommissionDue);
        Assert.True(answers.On.TransactionAmounts.SequenceEqual([0.30m, 0.30m]),
            $"{scenario}: Transactions charged {string.Join(",", answers.On.TransactionAmounts)} on the day.");

        // The dashboard agrees: today's two sales are covered, this week's uncovered evening sale
        // makes the week's profit unresolvable, and the coverage status reports it.
        var dashboard = answers.Dashboard;
        Assert.False(dashboard.Today.ProfitInputs.ResolutionUnavailable, $"{scenario}: the dashboard did not resolve today's covered sales.");
        Assert.Equal(2 * (SaleValue - SaleCost - 0.30m), dashboard.Today.ProfitInputs.NetSalesBeforeFees);
        Assert.True(dashboard.CurrentWeek.ProfitInputs.ResolutionUnavailable, $"{scenario}: the dashboard resolved this week's uncovered sale.");
        Assert.True(dashboard.StatusInputs.SiteCommissionCoverageAmbiguousOrMissing, $"{scenario}: the dashboard reported full coverage.");
    }

    private sealed record ReportDay(
        decimal CommissionDue,
        bool HasConfigurationGap,
        bool HasOverlap,
        IReadOnlyList<decimal?> TransactionAmounts);

    private sealed record Answers(MachineDashboardFacts Dashboard, ReportDay Before, ReportDay On);

    /// <summary>
    /// What each consumer answers, with the business calendar of <paramref name="timeZone"/> and the
    /// current instant at 04:00 local on the transition day: the machine dashboard's facts, and the
    /// Commission and Transactions reports for the evening before and for the transition day.
    /// </summary>
    private static async Task<Answers> AnswersAsync(SqliteConnection connection, TimeZoneInfo timeZone, DateTime transitionDay)
    {
        var clock = new FakeClock(Local(timeZone, transitionDay, 4, 0));
        var calendar = new ZonedBusinessCalendar(clock, timeZone);
        Assert.Equal(transitionDay, calendar.Today);

        await using var db = Context(connection);
        var dashboard = await new EfMachineDashboardFactsStore(db, TestFinancialUseCases.ProcessingFees(db, calendar), calendar)
            .GetFactsAsync(MachineId, SiteId, MachineDashboardWindow.Resolve(clock, calendar), CancellationToken.None);

        return new Answers(
            dashboard,
            await ReportDayAsync(db, calendar, transitionDay.AddDays(-1)),
            await ReportDayAsync(db, calendar, transitionDay));
    }

    private static async Task<ReportDay> ReportDayAsync(AppDbContext db, IBusinessCalendar calendar, DateTime businessDate)
    {
        var commission = Assert.Single((await new GetSiteCommissionReport(
                Fleet(), new EfSiteCommissionStore(db), new SiteNameResolver(), calendar)
            .Handle(businessDate, businessDate, null, CancellationToken.None)).Rows);
        var transactions = await new GetTransactionSalesReport(new EfTransactionSalesReportFactsProvider(db, calendar, Fleet()))
            .Handle(new TransactionSalesFilterDto(From: businessDate, To: businessDate), CancellationToken.None);
        return new ReportDay(
            commission.CommissionDue,
            commission.HasConfigurationGap,
            commission.HasOverlap,
            transactions.Rows.OrderBy(row => row.TransactionId).Select(row => row.CommissionAmount).ToList());
    }

    /// <summary>
    /// The fixture only proves something if the local midnight it straddles is not a UTC midnight:
    /// in Sydney the 00:30 sale is on the previous UTC date, in Los Angeles the 23:30 sale on the next.
    /// </summary>
    private static void AssertTheBoundaryCrossesAUtcDate(string zone, TimeZoneInfo timeZone, DateTime eveningBeforeUtc, DateTime justAfterMidnightUtc)
    {
        var calendar = new ZonedBusinessCalendar(new FakeClock(eveningBeforeUtc), timeZone);
        Assert.NotEqual(calendar.ToBusinessDate(eveningBeforeUtc), calendar.ToBusinessDate(justAfterMidnightUtc));
        Assert.True(eveningBeforeUtc.Date == justAfterMidnightUtc.Date,
            $"{zone}: the 23:30 and 00:30 sales should share one UTC date ({eveningBeforeUtc:o}, {justAfterMidnightUtc:o}).");
    }

    private static decimal Commission(CommissionType type, decimal term) =>
        type == CommissionType.PerTransaction ? term : SaleValue * term;

    /// <summary>A wall-clock time in the zone, as the UTC instant a sale would be stored at.</summary>
    private static DateTime Local(TimeZoneInfo timeZone, DateTime date, int hour, int minute) =>
        TimeZoneInfo.ConvertTimeToUtc(
            new DateTime(date.Year, date.Month, date.Day, hour, minute, 0, DateTimeKind.Unspecified), timeZone);

    private static async Task SeedAsync(SqliteConnection connection, SiteCommissionAgreement[] agreements, params DateTime[] saleInstantsUtc)
    {
        await using var seed = Context(connection);
        seed.NayaxProcessingFeeRates.Add(new NayaxProcessingFeeRate { EffectiveFrom = new DateTime(2020, 1, 1), FeeExGst = .20m });
        seed.SiteCommissionAgreements.AddRange(agreements);
        var id = 1;
        foreach (var instant in saleInstantsUtc)
            seed.NayaxSales.Add(new NayaxSales
            {
                TransactionID = id++,
                MachineID = MachineId,
                SettlementValue = SaleValue,
                CostOfGoodsSold = SaleCost,
                PaymentMethod = "Credit Card",
                TransactionStatusId = NayaxTransactionStatusIds.Completed,
                MachineAuthorizationTime = instant,
            });
        await seed.SaveChangesAsync();
    }

    private static SiteCommissionAgreement Agreement(CommissionType type, decimal term, DateTime from, DateTime? to) =>
        type == CommissionType.PerTransaction
            ? new SiteCommissionAgreement
            {
                SiteId = SiteId,
                EffectiveFrom = from,
                EffectiveTo = to,
                CommissionType = CommissionType.PerTransaction,
                CommissionRate = null,
                Basis = null,
                AmountPerTransaction = term,
            }
            : new SiteCommissionAgreement
            {
                SiteId = SiteId,
                EffectiveFrom = from,
                EffectiveTo = to,
                CommissionType = CommissionType.Percentage,
                CommissionRate = term,
                Basis = CommissionBasis.GrossSales,
            };

    private static INayaxLynxClient Fleet()
    {
        var nayax = new Mock<INayaxLynxClient>();
        nayax.Setup(x => x.GetMachinesAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<NayaxMachine> { new() { MachineID = MachineId, CustomerID = SiteId } });
        return nayax.Object;
    }

    private static async Task<SqliteConnection> CreateSqliteAsync()
    {
        var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var setup = Context(connection);
        await setup.Database.EnsureCreatedAsync();
        return connection;
    }

    private static AppDbContext Context(SqliteConnection connection) =>
        TestAppDbContext.Unrestricted(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options);
}
