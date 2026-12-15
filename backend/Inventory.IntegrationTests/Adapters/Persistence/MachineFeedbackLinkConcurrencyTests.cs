using Inventory.Application.Machines.FeedbackLinks;
using Inventory.Domain.Machines;
using Inventory.Domain.Tenancy;
using Inventory.Infrastructure.Data;
using Inventory.Infrastructure.Models;
using Inventory.Infrastructure.Persistence;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace InventoryApi.Tests.Adapters.Persistence;

/// <summary>
/// A machine's feedback link changed by two callers at once (issue #1411). "Present the revision you
/// read; a stale one writes nothing" is a check-then-write rule, and AGENTS.md requires a regression
/// test for a change that lands between a caller's read and its mutation.
///
/// <para>It runs against a real SQLite <strong>file</strong> with one connection per caller, because
/// a shared in-memory database is one connection and cannot have two writers. Each caller first
/// reads the link through its own store, exactly as the page reads it before offering a change;
/// another caller then commits; the first caller's write must be refused as stale and the winner's
/// row must survive untouched. The barrier cases release two writes together so the window
/// <c>BEGIN IMMEDIATE</c> has to close is actually opened, for an ordinary change and for two
/// competing first creations of the link.</para>
/// </summary>
public class MachineFeedbackLinkConcurrencyTests : IDisposable
{
    private const int BusinessA = 1;

    private static readonly DateTime At = new(2026, 12, 15, 1, 0, 0, DateTimeKind.Utc);

    private readonly string _databasePath =
        Path.Combine(Path.GetTempPath(), $"inventory-feedback-link-{Guid.NewGuid():N}.db");

    private readonly string _connectionString;

    public MachineFeedbackLinkConcurrencyTests()
    {
        _connectionString = new SqliteConnectionStringBuilder { DataSource = _databasePath }.ToString();

        using var db = TestAppDbContext.Unrestricted(Options());
        db.Database.Migrate();
        db.Businesses.Add(new Business
        {
            Id = BusinessA,
            Name = "Vending Co",
            Status = BusinessStatus.Active,
            CreatedAtUtc = At,
        });
        db.SaveChanges();
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        if (File.Exists(_databasePath))
        {
            File.Delete(_databasePath);
        }

        GC.SuppressFinalize(this);
    }

    private DbContextOptions<AppDbContext> Options() =>
        new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_connectionString).Options;

    private static ActorIdentity Actor(string objectId)
    {
        Assert.True(ActorIdentity.TryCreate("11111111-1111-1111-1111-111111111111", objectId, out var actor));
        return actor!;
    }

    private static readonly ActorIdentity First = Actor("22222222-2222-2222-2222-222222222222");
    private static readonly ActorIdentity Second = Actor("33333333-3333-3333-3333-333333333333");

    private long SeedMachine()
    {
        using var db = TestAppDbContext.For(Options(), BusinessA);
        var machine = new LocalMachine { Name = "Gym foyer" };
        db.Machines.Add(machine);
        db.SaveChanges();
        return machine.Id;
    }

    private static MachineFeedbackLinkWrite Write(
        long machineId,
        MachineFeedbackLinkChange change,
        int? expectedRevision,
        ActorIdentity actor,
        DateTime at,
        string? label = null) =>
        new(machineId, change, expectedRevision, label, MachineFeedbackLinkPolicy.NewToken(), actor, at);

    /// <summary>One caller's own context over its own connection, the way one HTTP request arrives.</summary>
    private async Task<MachineFeedbackLinkWriteAttempt> WriteAsync(MachineFeedbackLinkWrite write)
    {
        await using var db = TestAppDbContext.For(Options(), BusinessA);
        return await new EfMachineFeedbackLinkStore(db).WriteAsync(write, CancellationToken.None);
    }

    private async Task<MachineFeedbackLinkView> ReadAsync(long machineId)
    {
        await using var db = TestAppDbContext.For(Options(), BusinessA);
        return (await new EfMachineFeedbackLinkStore(db).GetAsync(machineId, CancellationToken.None))!;
    }

    private async Task<List<MachineFeedbackLink>> LinksAsync()
    {
        await using var db = TestAppDbContext.Unrestricted(Options());
        return await db.MachineFeedbackLinks.AsNoTracking().OrderBy(link => link.Id).ToListAsync();
    }

    private static async Task<MachineFeedbackLinkWriteAttempt[]> RaceAsync(
        params Func<Task<MachineFeedbackLinkWriteAttempt>>[] operations)
    {
        using var barrier = new Barrier(operations.Length);
        return await Task.WhenAll(operations.Select(operation => Task.Run(async () =>
        {
            barrier.SignalAndWait();
            return await operation();
        })));
    }

    /// <summary>
    /// Two callers read revision 1 on their own connections. The second commits a disable; the
    /// first then presents the revision it read, for every kind of change, and each is refused as
    /// stale with the current link, leaving the second caller's row exactly as it committed it.
    /// </summary>
    [Theory]
    [InlineData(MachineFeedbackLinkChange.Enabled)]
    [InlineData(MachineFeedbackLinkChange.Disabled)]
    [InlineData(MachineFeedbackLinkChange.Rotated)]
    public async Task A_revision_made_stale_by_another_committed_change_is_refused_without_overwriting_it(
        MachineFeedbackLinkChange change)
    {
        var machineId = SeedMachine();
        await WriteAsync(Write(machineId, MachineFeedbackLinkChange.Enabled, null, First, At, "Gym foyer"));

        var firstRead = await ReadAsync(machineId);
        var secondRead = await ReadAsync(machineId);
        Assert.Equal((1, 1), (firstRead.Revision, secondRead.Revision));

        var winner = await WriteAsync(Write(
            machineId, MachineFeedbackLinkChange.Disabled, secondRead.Revision, Second, At.AddMinutes(1)));
        Assert.Equal(MachineFeedbackLinkWriteOutcome.Succeeded, winner.Outcome);
        var committed = Assert.Single(await LinksAsync());

        var stale = await WriteAsync(Write(
            machineId, change, firstRead.Revision, First, At.AddMinutes(2), "Overwritten"));

        Assert.Equal(MachineFeedbackLinkWriteOutcome.Conflict, stale.Outcome);
        Assert.Equal(MachineFeedbackLinkPolicy.StaleRevisionRefusal, stale.Refusal);
        Assert.Equal((MachineFeedbackLinkState.Disabled, (int?)2), (stale.Link!.State, stale.Link.Revision));

        var after = Assert.Single(await LinksAsync());
        Assert.Equal(
            (committed.Token, committed.PublicLabel, committed.IsEnabled, committed.Revision, committed.DisabledAtUtc,
             committed.ChangedAtUtc, committed.ChangedByObjectId, committed.RetiredAtUtc),
            (after.Token, after.PublicLabel, after.IsEnabled, after.Revision, after.DisabledAtUtc,
             after.ChangedAtUtc, after.ChangedByObjectId, after.RetiredAtUtc));
        Assert.Equal(Second.ObjectId, after.ChangedByObjectId);
    }

    /// <summary>
    /// Two callers who both read revision 1 write at the same instant on two connections: exactly
    /// one succeeds, the other is a conflict, and the stored link is the winner's alone.
    /// </summary>
    [Fact]
    public async Task Two_concurrent_changes_from_the_same_revision_leave_exactly_one_winner()
    {
        var machineId = SeedMachine();
        await WriteAsync(Write(machineId, MachineFeedbackLinkChange.Enabled, null, First, At, "Gym foyer"));

        var answers = await RaceAsync(
            () => WriteAsync(Write(machineId, MachineFeedbackLinkChange.Enabled, 1, First, At.AddMinutes(1), "Label from first")),
            () => WriteAsync(Write(machineId, MachineFeedbackLinkChange.Enabled, 1, Second, At.AddMinutes(1), "Label from second")));

        var won = Assert.Single(answers, answer => answer.Outcome == MachineFeedbackLinkWriteOutcome.Succeeded);
        Assert.Single(answers, answer => answer.Outcome == MachineFeedbackLinkWriteOutcome.Conflict);

        var stored = Assert.Single(await LinksAsync());
        Assert.Equal((won.Link!.PublicLabel, 2), (stored.PublicLabel, stored.Revision));
    }

    /// <summary>
    /// Two callers who both saw "no link" turn it on at the same instant: exactly one link is
    /// created, the other caller is told the link now exists, and the machine has one current row.
    /// </summary>
    [Fact]
    public async Task Two_competing_first_creations_create_exactly_one_link()
    {
        var machineId = SeedMachine();
        Assert.Equal(MachineFeedbackLinkState.None, (await ReadAsync(machineId)).State);

        var answers = await RaceAsync(
            () => WriteAsync(Write(machineId, MachineFeedbackLinkChange.Enabled, null, First, At, "Label from first")),
            () => WriteAsync(Write(machineId, MachineFeedbackLinkChange.Enabled, null, Second, At, "Label from second")));

        var won = Assert.Single(answers, answer => answer.Outcome == MachineFeedbackLinkWriteOutcome.Succeeded);
        var lost = Assert.Single(answers, answer => answer.Outcome == MachineFeedbackLinkWriteOutcome.Conflict);
        Assert.Equal(won.Link!.Token, lost.Link!.Token);

        var stored = Assert.Single(await LinksAsync());
        Assert.Equal((won.Link.Token, won.Link.PublicLabel, 1), (stored.Token, stored.PublicLabel, stored.Revision));
    }

    /// <summary>
    /// A rotation and a disable released together from revision 1: one wins and the other is a
    /// conflict, so the machine ends with exactly one current link and never two.
    /// </summary>
    [Fact]
    public async Task A_concurrent_rotation_and_disable_leave_one_current_link()
    {
        var machineId = SeedMachine();
        await WriteAsync(Write(machineId, MachineFeedbackLinkChange.Enabled, null, First, At, "Gym foyer"));

        var answers = await RaceAsync(
            () => WriteAsync(Write(machineId, MachineFeedbackLinkChange.Rotated, 1, First, At.AddMinutes(1))),
            () => WriteAsync(Write(machineId, MachineFeedbackLinkChange.Disabled, 1, Second, At.AddMinutes(1))));

        Assert.Single(answers, answer => answer.Outcome == MachineFeedbackLinkWriteOutcome.Succeeded);
        Assert.Single(answers, answer => answer.Outcome == MachineFeedbackLinkWriteOutcome.Conflict);

        var current = Assert.Single(await LinksAsync(), link => link.RetiredAtUtc is null);
        Assert.Equal(2, current.Revision);
    }
}
