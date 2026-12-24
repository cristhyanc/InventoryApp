using Inventory.Application.Commissions;
using Inventory.Domain.FinancialConfiguration;
using Inventory.Domain.Exceptions;
using Inventory.Domain.Tenancy;
using Inventory.Infrastructure.Persistence;
using InventoryApi.Controllers;
using Inventory.Infrastructure.Data;
using InventoryApi.DTOs;
using Inventory.Infrastructure.Models;
using InventoryApi.Tests.Application.Gst;
using InventoryApi.Tests.Application.Tenancy;
using InventoryApi.Tests.Application.Time;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Moq;
using Xunit;

namespace InventoryApi.Tests.Controllers;

/// <summary>
/// SiteCommissionsController.SaveAgreement no longer returns Conflict(...) directly for an
/// overlapping agreement (issue #59): it throws DomainConflictException, which
/// DomainExceptionHandler now maps centrally to the same 409 this action used to build directly.
/// Its unrelated manual bad-request validation is unchanged.
/// </summary>
public class SiteCommissionsControllerTests
{
    private static AppDbContext CreateDbContext(int businessId)
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        return TestAppDbContext.For(options, businessId);
    }

    private static SiteCommissionsController CreateController(AppDbContext db) =>
        Controller(db, new Mock<IGetSiteCommissionReport>().Object);

    private static SiteCommissionsController Controller(AppDbContext db, IGetSiteCommissionReport report)
    {
        var store = new EfSiteCommissionStore(db);
        return new(
            report,
            new GetSiteCommissionAgreements(store),
            new SaveSiteCommissionAgreement(store),
            new EndSiteCommissionAgreement(
                store,
                new FakeCurrentBusinessProvider(1),
                FakeAuthenticatedActorAccessor.Identified(Actor),
                new RecordingAudit(),
                new FakeClock(new DateTime(2026, 11, 16, 3, 0, 0, DateTimeKind.Utc))),
            new GetSiteCommissionExportRows(report),
            new Inventory.Infrastructure.Reporting.ReportExportFileWriter());
    }

    private static ActorIdentity Actor
    {
        get
        {
            ActorIdentity.TryCreate(
                "11111111-1111-1111-1111-111111111111",
                "22222222-2222-2222-2222-222222222222",
                out var actor);
            return actor!;
        }
    }

    private sealed class RecordingAudit : ISiteCommissionAgreementAudit
    {
        public void Record(SiteCommissionAgreementEndedAuditEntry entry)
        {
        }
    }

    private static SiteCommissionAgreementDto Dto(long siteId, DateTime from, DateTime? to) =>
        new(siteId, from, to, 0.1m, CommissionFrequency.Monthly, CommissionBasis.GrossSales, 14);

    [Fact]
    public async Task SaveAgreement_throws_domain_conflict_exception_for_an_overlapping_agreement()
    {
        using var db = CreateDbContext(1);
        db.SiteCommissionAgreements.Add(new SiteCommissionAgreement
        {
            SiteId = 1,
            EffectiveFrom = new DateTime(2026, 1, 1),
            EffectiveTo = null,
            CommissionRate = 0.1m,
            Frequency = CommissionFrequency.Monthly,
            Basis = CommissionBasis.GrossSales,
        });
        await db.SaveChangesAsync();
        var controller = CreateController(db);

        await Assert.ThrowsAsync<DomainConflictException>(() =>
            controller.SaveAgreement(Dto(1, new DateTime(2026, 2, 1), null), CancellationToken.None));
    }

    [Fact]
    public async Task SaveAgreement_still_returns_bad_request_for_invalid_values()
    {
        using var db = CreateDbContext(1);
        var controller = CreateController(db);

        var result = await controller.SaveAgreement(Dto(1, new DateTime(2026, 2, 1), new DateTime(2026, 1, 1)), CancellationToken.None);

        var badRequest = Assert.IsType<BadRequestObjectResult>(result.Result);
        Assert.Equal("Commission agreement values are invalid.", badRequest.Value);
    }

    /// <summary>
    /// Issue #1421: whose subtotal is partial travels with the subtotal into the response. The party
    /// with a gap is published as incomplete with its own warning while the party beside it stays
    /// complete, and the site row's own flags keep describing the combined figure.
    /// </summary>
    [Fact]
    public async Task Get_publishes_each_partys_own_completeness()
    {
        using var db = CreateDbContext(1);
        var report = new Mock<IGetSiteCommissionReport>();
        report.Setup(x => x.Handle(
                It.IsAny<DateTime>(), It.IsAny<DateTime>(), It.IsAny<long?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new SiteCommissionReport(Period, Period, [PartlyCoveredSite]));
        var controller = Controller(db, report.Object);

        var response = await controller.Get(Period, Period, null, CancellationToken.None);

        var row = Assert.Single(response.Rows);
        Assert.True(row.HasConfigurationGap);
        var site = Assert.Single(row.Parties, party => party.PaidTo == "Site");
        Assert.True(site.IsComplete);
        Assert.False(site.HasConfigurationGap);
        Assert.Null(site.DataQuality);
        var jnv = Assert.Single(row.Parties, party => party.PaidTo == "JNV Vending");
        Assert.False(jnv.IsComplete);
        Assert.True(jnv.HasConfigurationGap);
        Assert.False(jnv.HasOverlap);
        Assert.Equal(SiteCommissionPartyReportRow.ConfigurationGapWarning, jnv.DataQuality);
    }

    /// <summary>
    /// Issue #1443: each party's term segments reach the response, so a party whose amount per
    /// transaction changed during the period is published with the commission owed under each amount
    /// and the dates each covered - while the party's own type and amount stay null, because no
    /// single set of terms describes it.
    /// </summary>
    [Fact]
    public async Task Get_publishes_each_partys_term_segments()
    {
        using var db = CreateDbContext(1);
        var report = new Mock<IGetSiteCommissionReport>();
        report.Setup(x => x.Handle(
                It.IsAny<DateTime>(), It.IsAny<DateTime>(), It.IsAny<long?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new SiteCommissionReport(PeriodStart, PeriodEnd, [SiteWithAChangedParty]));
        var controller = Controller(db, report.Object);

        var response = await controller.Get(PeriodStart, PeriodEnd, null, CancellationToken.None);

        var jnv = Assert.Single(Assert.Single(response.Rows).Parties, party => party.PaidTo == "JNV Vending");
        Assert.Null(jnv.CommissionType);
        Assert.Null(jnv.AmountPerTransaction);
        Assert.Equal(2.00m, jnv.CommissionDue);

        Assert.Equal(2, jnv.Segments.Count);
        Assert.Equal(CommissionType.PerTransaction, jnv.Segments[0].CommissionType);
        Assert.Equal(0.10m, jnv.Segments[0].AmountPerTransaction);
        Assert.Null(jnv.Segments[0].CommissionRate);
        Assert.Null(jnv.Segments[0].Basis);
        Assert.Equal(PeriodStart, jnv.Segments[0].From);
        Assert.Equal(new DateTime(2026, 12, 15), jnv.Segments[0].To);
        Assert.Equal(10, jnv.Segments[0].ChargedTransactionCount);
        Assert.Equal(1.00m, jnv.Segments[0].CommissionDue);
        Assert.Equal(0.20m, jnv.Segments[1].AmountPerTransaction);
        Assert.Equal(new DateTime(2026, 12, 16), jnv.Segments[1].From);
        Assert.Equal(PeriodEnd, jnv.Segments[1].To);
        Assert.Equal(1.00m, jnv.Segments[1].CommissionDue);
        Assert.Equal(jnv.CommissionDue, jnv.Segments.Sum(segment => segment.CommissionDue));

        // A party with one set of terms publishes exactly one segment carrying its own figures.
        var site = Assert.Single(Assert.Single(response.Rows).Parties, party => party.PaidTo == "Site");
        var only = Assert.Single(site.Segments);
        Assert.Equal(CommissionType.Percentage, only.CommissionType);
        Assert.Equal(0.10m, only.CommissionRate);
        Assert.Equal(CommissionBasis.GrossSales, only.Basis);
        Assert.Equal(site.CommissionDue, only.CommissionDue);
    }

    private static readonly DateTime Period = new(2026, 10, 5);

    private static readonly DateTime PeriodStart = new(2026, 12, 1);

    private static readonly DateTime PeriodEnd = new(2026, 12, 31);

    /// <summary>
    /// The site paid an unchanged 10% of gross sales, and JNV Vending $0.10 per transaction to 15
    /// December and $0.20 after it: $1.00 under each amount (issue #1443).
    /// </summary>
    private static SiteCommissionReportRow SiteWithAChangedParty =>
        new(91, "Rebel", PeriodStart, PeriodEnd, CommissionFrequency.Monthly, CommissionBasis.GrossSales,
            300m, 300m, 0m, 300m, 0.10m, 32m, [], [])
        {
            UsesMultipleRates = true,
            ChargedTransactionCount = 15,
            Parties =
            [
                new("Site", CommissionType.Percentage, 0.10m, CommissionBasis.GrossSales, null, 300m, 0, 30m)
                {
                    Segments =
                    [
                        new(CommissionType.Percentage, 0.10m, CommissionBasis.GrossSales, null,
                            PeriodStart, PeriodEnd, 300m, 0, 30m),
                    ],
                },
                new("JNV Vending", null, null, null, null, 30m, 15, 2.00m)
                {
                    Segments =
                    [
                        new(CommissionType.PerTransaction, null, null, 0.10m,
                            PeriodStart, new DateTime(2026, 12, 15), 20m, 10, 1.00m),
                        new(CommissionType.PerTransaction, null, null, 0.20m,
                            new DateTime(2026, 12, 16), PeriodEnd, 10m, 5, 1.00m),
                    ],
                },
            ],
        };

    /// <summary>
    /// The site paid $0.20 throughout and JNV Vending $0.10 with one day uncovered: $0.60 complete,
    /// $0.20 partial, $0.80 provisional in total.
    /// </summary>
    private static SiteCommissionReportRow PartlyCoveredSite =>
        new(91, "Rebel", Period, Period, CommissionFrequency.Monthly, null,
            6m, 6m, 0m, 6m, null, 0.80m, [], [],
            "Commission agreements exist but do not cover one or more sales. Incomplete commission coverage affects JNV Vending.")
        {
            HasConfigurationGap = true,
            CommissionType = CommissionType.PerTransaction,
            AmountPerTransaction = 0.20m,
            ChargedTransactionCount = 3,
            Parties =
            [
                new("Site", CommissionType.PerTransaction, null, null, 0.20m, 6m, 3, 0.60m),
                new("JNV Vending", CommissionType.PerTransaction, null, null, 0.10m, 4m, 2, 0.20m)
                {
                    HasConfigurationGap = true,
                },
            ],
        };
}
