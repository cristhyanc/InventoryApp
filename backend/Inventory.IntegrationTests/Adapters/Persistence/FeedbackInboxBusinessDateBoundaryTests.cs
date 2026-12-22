using Inventory.Application.Feedback.Inbox;
using Inventory.Application.Machines;
using Inventory.Application.Tenancy;
using Inventory.Domain.Feedback;
using Inventory.Domain.Machines;
using Inventory.Domain.Tenancy;
using Inventory.Infrastructure.Data;
using Inventory.Infrastructure.Models;
using Inventory.Infrastructure.Persistence;
using Inventory.Infrastructure.Time;
using InventoryApi.Tests.Application.Access;
using InventoryApi.Tests.Application.Tenancy;
using InventoryApi.Tests.Application.Time;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Moq;
using Xunit;

namespace InventoryApi.Tests.Adapters.Persistence;

/// <summary>
/// The inbox's received-date filter is a pair of inclusive <em>business</em> dates in the business's
/// own time zone (issue #1413, AGENTS.md § Reporting dates and filters), proved over the production
/// <see cref="ZonedBusinessCalendar"/> and relational SQLite rather than a fake calendar.
///
/// <para>AGENTS.md requires timezone behaviour to be proved in two zones across each one's
/// daylight-saving transitions, so each case puts three pieces of feedback around local midnight on
/// a day the clocks change:</para>
///
/// <list type="bullet">
/// <item><c>Australia/Sydney</c> (UTC+10/+11): daylight saving ends on Sunday 5 April 2026 and
/// starts on Sunday 4 October 2026. Feedback just after local midnight is on the <em>previous</em>
/// UTC date, so a filter that read the requested dates as UTC would put it on the wrong day.</item>
/// <item><c>America/Los_Angeles</c> (UTC-8/-7): daylight saving starts on Sunday 8 March 2026 and
/// ends on Sunday 1 November 2026. Feedback just before local midnight is on the <em>next</em> UTC
/// date, which is the same mistake in the other direction.</item>
/// </list>
///
/// <para>On each transition day the 23:30 piece the evening before belongs to the previous business
/// day, and the 00:30 and 03:30 pieces (the second after the clocks have moved) belong to the
/// transition day - which is 23, 24 or 25 hours long.</para>
/// </summary>
public class FeedbackInboxBusinessDateBoundaryTests
{
    private const int BusinessId = 1;

    public static TheoryData<string, DateTime> TransitionDays()
    {
        var data = new TheoryData<string, DateTime>();
        data.Add("Australia/Sydney", new DateTime(2026, 4, 5));
        data.Add("Australia/Sydney", new DateTime(2026, 10, 4));
        data.Add("America/Los_Angeles", new DateTime(2026, 3, 8));
        data.Add("America/Los_Angeles", new DateTime(2026, 11, 1));
        return data;
    }

    /// <summary>
    /// A request for the transition day alone returns exactly the two pieces received on it in local
    /// time, and a request for the day before returns exactly the one received that evening - even
    /// though the evening piece and the just-after-midnight piece share one UTC date.
    /// </summary>
    [Theory]
    [MemberData(nameof(TransitionDays))]
    public async Task One_business_day_holds_exactly_the_feedback_received_on_it_locally(
        string zone, DateTime transitionDay)
    {
        var timeZone = BusinessTimeZones.Resolve(zone);
        var eveningBefore = Local(timeZone, transitionDay.AddDays(-1), 23, 30);
        var justAfterMidnight = Local(timeZone, transitionDay, 0, 30);
        var afterTheClocksMoved = Local(timeZone, transitionDay, 3, 30);

        // The point of the fixture: without a business calendar, the first two would be one day.
        Assert.Equal(eveningBefore.Date, justAfterMidnight.Date);

        await using var connection = new SqliteConnection("Data Source=:memory:");
        var options = await CreateSqliteAsync(connection, zone);
        var machine = await SeedMachineAsync(options);
        await SeedFeedbackAsync(options, machine, eveningBefore);
        await SeedFeedbackAsync(options, machine, justAfterMidnight);
        await SeedFeedbackAsync(options, machine, afterTheClocksMoved);

        await using var db = TestAppDbContext.For(options, BusinessId);
        var inbox = UseCase(db, timeZone, machine);

        var onTheDay = await inbox.List(
            new FeedbackInboxQuery(From: transitionDay, To: transitionDay), CancellationToken.None);
        var theDayBefore = await inbox.List(
            new FeedbackInboxQuery(From: transitionDay.AddDays(-1), To: transitionDay.AddDays(-1)),
            CancellationToken.None);

        Assert.Equal(
            [afterTheClocksMoved, justAfterMidnight],
            onTheDay.Page!.Items.Select(item => item.ReceivedAtUtc));
        Assert.Equal([eveningBefore], theDayBefore.Page!.Items.Select(item => item.ReceivedAtUtc));
    }

    /// <summary>
    /// An inclusive two-day range covers both days end to end, with nothing counted twice and
    /// nothing dropped at the boundary the clocks moved across.
    /// </summary>
    [Theory]
    [MemberData(nameof(TransitionDays))]
    public async Task An_inclusive_range_covers_both_business_days_exactly_once(
        string zone, DateTime transitionDay)
    {
        var timeZone = BusinessTimeZones.Resolve(zone);
        var eveningBefore = Local(timeZone, transitionDay.AddDays(-1), 23, 30);
        var justAfterMidnight = Local(timeZone, transitionDay, 0, 30);
        var afterTheClocksMoved = Local(timeZone, transitionDay, 3, 30);

        await using var connection = new SqliteConnection("Data Source=:memory:");
        var options = await CreateSqliteAsync(connection, zone);
        var machine = await SeedMachineAsync(options);
        await SeedFeedbackAsync(options, machine, eveningBefore);
        await SeedFeedbackAsync(options, machine, justAfterMidnight);
        await SeedFeedbackAsync(options, machine, afterTheClocksMoved);
        // A piece from well outside the range, which must stay outside it.
        await SeedFeedbackAsync(options, machine, Local(timeZone, transitionDay.AddDays(3), 12, 0));

        await using var db = TestAppDbContext.For(options, BusinessId);

        var page = await UseCase(db, timeZone, machine).List(
            new FeedbackInboxQuery(From: transitionDay.AddDays(-1), To: transitionDay),
            CancellationToken.None);

        Assert.Equal(3, page.Page!.TotalCount);
        Assert.Equal(
            [afterTheClocksMoved, justAfterMidnight, eveningBefore],
            page.Page.Items.Select(item => item.ReceivedAtUtc));
    }

    /// <summary>
    /// A range whose last business day is the last date a calendar can represent is open at the top
    /// over the production calendar as well: that day has no day after it to resolve an exclusive
    /// boundary in, and needs none, because nothing can be received after the last representable
    /// instant. The <em>lower</em> boundary is still the business day's own midnight - which these
    /// transition days are here to prove is not the UTC date - so an open top widens the range at one
    /// end only.
    ///
    /// <para>Before this rule, adding a day to that date threw before the calendar was asked at all,
    /// so <c>to=9999-12-31</c> failed the request instead of listing.</para>
    /// </summary>
    [Theory]
    [MemberData(nameof(TransitionDays))]
    public async Task A_range_ending_on_the_last_representable_date_is_open_at_the_top(
        string zone, DateTime transitionDay)
    {
        var timeZone = BusinessTimeZones.Resolve(zone);
        var eveningBefore = Local(timeZone, transitionDay.AddDays(-1), 23, 30);
        var justAfterMidnight = Local(timeZone, transitionDay, 0, 30);
        var afterTheClocksMoved = Local(timeZone, transitionDay, 3, 30);

        await using var connection = new SqliteConnection("Data Source=:memory:");
        var options = await CreateSqliteAsync(connection, zone);
        var machine = await SeedMachineAsync(options);
        await SeedFeedbackAsync(options, machine, eveningBefore);
        await SeedFeedbackAsync(options, machine, justAfterMidnight);
        await SeedFeedbackAsync(options, machine, afterTheClocksMoved);

        await using var db = TestAppDbContext.For(options, BusinessId);
        var inbox = UseCase(db, timeZone, machine);

        var everything = await inbox.List(
            new FeedbackInboxQuery(To: DateTime.MaxValue.Date), CancellationToken.None);
        Assert.Equal(3, everything.Page!.TotalCount);

        var fromTheTransitionDay = await inbox.List(
            new FeedbackInboxQuery(From: transitionDay, To: DateTime.MaxValue.Date), CancellationToken.None);
        Assert.Equal(
            [afterTheClocksMoved, justAfterMidnight],
            fromTheTransitionDay.Page!.Items.Select(item => item.ReceivedAtUtc));
    }

    /// <summary>
    /// The inbox over a real calendar and the real store, with the provider's site names deliberately
    /// absent - this fixture is about dates, and a business with no usable Nayax connection answers
    /// exactly the same way.
    /// </summary>
    private static FeedbackInbox UseCase(AppDbContext db, TimeZoneInfo timeZone, long machineId)
    {
        var machines = new Mock<ILocalMachineStore>();
        machines
            .Setup(x => x.GetActivationsAsync(It.IsAny<IReadOnlyCollection<long>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((IReadOnlyCollection<long> ids, CancellationToken _) =>
                ids.Where(id => id == machineId)
                    .ToDictionary(id => id, id => new LocalMachineActivation(id, true)));

        var siteNames = new Mock<IFeedbackSiteNameResolver>();
        siteNames
            .Setup(x => x.ResolveAsync(It.IsAny<IReadOnlyCollection<long>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Dictionary<long, string>());

        var scope = new BusinessScope();
        scope.Resolve(Inventory.Domain.Tenancy.BusinessId.From(BusinessId));

        var clock = new FakeClock(new DateTime(2026, 12, 21, 4, 15, 0, DateTimeKind.Utc));
        Assert.True(ActorIdentity.TryCreate(
            "99999999-9999-9999-9999-999999999999", "11111111-1111-1111-1111-111111111111", out var actor));

        return new FeedbackInbox(
            new EfFeedbackInboxStore(db),
            siteNames.Object,
            machines.Object,
            new ZonedBusinessCalendar(clock, timeZone),
            scope,
            new FakeRolePreviewAccessor(),
            FakeAuthenticatedActorAccessor.Identified(actor!),
            clock);
    }

    private static DateTime Local(TimeZoneInfo timeZone, DateTime date, int hour, int minute) =>
        TimeZoneInfo.ConvertTimeToUtc(
            new DateTime(date.Year, date.Month, date.Day, hour, minute, 0, DateTimeKind.Unspecified), timeZone);

    private static async Task<DbContextOptions<AppDbContext>> CreateSqliteAsync(
        SqliteConnection connection, string timeZoneId)
    {
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options;
        await using var setup = TestAppDbContext.Unrestricted(options);
        await setup.Database.EnsureCreatedAsync();
        setup.Businesses.Add(new Business
        {
            Id = BusinessId,
            Name = "Vending Co",
            TimeZoneId = timeZoneId,
            Status = BusinessStatus.Active,
            CreatedAtUtc = new DateTime(2025, 1, 1, 0, 0, 0, DateTimeKind.Utc),
        });
        await setup.SaveChangesAsync();
        return options;
    }

    private static async Task<long> SeedMachineAsync(DbContextOptions<AppDbContext> options)
    {
        await using var seed = TestAppDbContext.Unrestricted(options);
        var machine = new LocalMachine { BusinessId = BusinessId, Name = "Lobby", IsActive = true };
        seed.Machines.Add(machine);
        await seed.SaveChangesAsync();
        return machine.Id;
    }

    private static async Task SeedFeedbackAsync(
        DbContextOptions<AppDbContext> options, long machineId, DateTime receivedAtUtc)
    {
        await using var seed = TestAppDbContext.Unrestricted(options);

        // A machine has at most one current link (the filtered unique index of issue #1411), so every
        // submission of one machine goes through the link it already has.
        var link = await seed.MachineFeedbackLinks.SingleOrDefaultAsync(
            candidate => candidate.MachineId == machineId && candidate.RetiredAtUtc == null);
        if (link is null)
        {
            var token = MachineFeedbackLinkPolicy.NewToken();
            link = new MachineFeedbackLink
            {
                BusinessId = BusinessId,
                MachineId = machineId,
                Token = token,
                TokenHash = MachineFeedbackLinkPolicy.HashToken(token),
                PublicLabel = "Lobby",
                IsEnabled = true,
                Revision = 1,
                CreatedAtUtc = receivedAtUtc,
                ChangedAtUtc = receivedAtUtc,
                ChangedByDirectoryTenantId = "99999999-9999-9999-9999-999999999999",
                ChangedByObjectId = "11111111-1111-1111-1111-111111111111",
            };
            seed.MachineFeedbackLinks.Add(link);
            await seed.SaveChangesAsync();
        }

        seed.CustomerFeedback.Add(new CustomerFeedbackItem
        {
            BusinessId = BusinessId,
            MachineId = machineId,
            LinkId = link.Id,
            ClientRequestId = Guid.NewGuid(),
            Category = CustomerFeedbackCategory.General,
            Message = "Nice machine",
            ReceivedAtUtc = receivedAtUtc,
            Status = CustomerFeedbackStatus.New,
        });
        await seed.SaveChangesAsync();
    }
}
