using Inventory.Application.Machines;
using Inventory.Application.Machines.FeedbackLinks;
using Inventory.Application.SupportSessions;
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
/// A machine's customer feedback link (issue #1411), against the real relational schema: the
/// revision rule, turning the link on and off, rotating it, the "one current link per machine" and
/// tenant rules the database enforces, and what deleting the machine does to its links.
/// </summary>
public class EfMachineFeedbackLinkStoreTests
{
    private const int BusinessA = 1;
    private const int BusinessB = 2;

    private static readonly DateTime At = new(2026, 12, 15, 1, 0, 0, DateTimeKind.Utc);
    private static readonly ActorIdentity Actor = CreateActor();

    private static ActorIdentity CreateActor()
    {
        Assert.True(ActorIdentity.TryCreate(
            "11111111-1111-1111-1111-111111111111", "22222222-2222-2222-2222-222222222222", out var actor));
        return actor!;
    }

    private static async Task<DbContextOptions<AppDbContext>> CreateSqliteAsync(SqliteConnection connection)
    {
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options;
        await using var setup = TestAppDbContext.Unrestricted(options);
        await setup.Database.EnsureCreatedAsync();
        setup.Businesses.Add(new Business { Id = BusinessA, Name = "Vending A", Status = BusinessStatus.Active, CreatedAtUtc = At });
        setup.Businesses.Add(new Business { Id = BusinessB, Name = "Vending B", Status = BusinessStatus.Active, CreatedAtUtc = At });
        await setup.SaveChangesAsync();
        return options;
    }

    private static async Task<long> SeedMachineAsync(
        DbContextOptions<AppDbContext> options, int businessId, string name = "Lobby", bool isActive = true)
    {
        await using var seed = TestAppDbContext.Unrestricted(options);
        var machine = new LocalMachine { BusinessId = businessId, Name = name, IsActive = isActive };
        seed.Machines.Add(machine);
        await seed.SaveChangesAsync();
        return machine.Id;
    }

    private static MachineFeedbackLinkWrite Write(
        long machineId,
        MachineFeedbackLinkChange change,
        int? expectedRevision,
        string? label = null,
        string? token = null,
        DateTime? at = null) =>
        new(machineId, change, expectedRevision, label, token ?? MachineFeedbackLinkPolicy.NewToken(), Actor, at ?? At);

    private static async Task<MachineFeedbackLinkWriteAttempt> WriteAsync(
        DbContextOptions<AppDbContext> options, int businessId, MachineFeedbackLinkWrite write)
    {
        await using var db = TestAppDbContext.For(options, businessId);
        return await new EfMachineFeedbackLinkStore(db).WriteAsync(write, CancellationToken.None);
    }

    private static async Task<MachineFeedbackLinkView?> GetAsync(
        DbContextOptions<AppDbContext> options, int businessId, long machineId)
    {
        await using var db = TestAppDbContext.For(options, businessId);
        return await new EfMachineFeedbackLinkStore(db).GetAsync(machineId, CancellationToken.None);
    }

    private static async Task<List<MachineFeedbackLink>> AllLinksAsync(DbContextOptions<AppDbContext> options)
    {
        await using var db = TestAppDbContext.Unrestricted(options);
        return await db.MachineFeedbackLinks.AsNoTracking().OrderBy(link => link.Id).ToListAsync();
    }

    [Fact]
    public async Task A_machine_starts_with_no_link_and_another_business_cannot_see_the_machine()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        var options = await CreateSqliteAsync(connection);
        var machineId = await SeedMachineAsync(options, BusinessA);

        var view = await GetAsync(options, BusinessA, machineId);
        Assert.NotNull(view);
        Assert.Equal(
            (MachineFeedbackLinkState.None, (string?)null, (int?)null, false),
            (view!.State, view.Token, view.Revision, view.IsUsable));

        Assert.Null(await GetAsync(options, BusinessB, machineId));
        var refused = await WriteAsync(options, BusinessB, Write(machineId, MachineFeedbackLinkChange.Enabled, null, "Lobby"));
        Assert.Equal(MachineFeedbackLinkWriteOutcome.NotFound, refused.Outcome);
        Assert.Empty(await AllLinksAsync(options));
    }

    [Fact]
    public async Task Enabling_creates_the_link_at_revision_one_stamped_with_the_callers_business()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        var options = await CreateSqliteAsync(connection);
        var machineId = await SeedMachineAsync(options, BusinessA);
        var token = MachineFeedbackLinkPolicy.NewToken();

        var attempt = await WriteAsync(
            options, BusinessA, Write(machineId, MachineFeedbackLinkChange.Enabled, null, "Gym foyer", token));

        Assert.Equal(MachineFeedbackLinkWriteOutcome.Succeeded, attempt.Outcome);
        Assert.Equal(
            (MachineFeedbackLinkState.Enabled, token, "Gym foyer", (int?)1, true),
            (attempt.Link!.State, attempt.Link.Token, attempt.Link.PublicLabel, attempt.Link.Revision, attempt.Link.IsUsable));

        var stored = Assert.Single(await AllLinksAsync(options));
        Assert.Equal(BusinessA, stored.BusinessId);
        Assert.Equal(machineId, stored.MachineId);
        Assert.Equal(token, stored.Token);
        Assert.Equal(MachineFeedbackLinkPolicy.HashToken(token), stored.TokenHash);
        Assert.Null(stored.RetiredAtUtc);
        Assert.Equal((Actor.DirectoryTenantId, Actor.ObjectId), (stored.ChangedByDirectoryTenantId, stored.ChangedByObjectId));
        Assert.Equal(DateTimeKind.Utc, stored.CreatedAtUtc.Kind);
    }

    [Fact]
    public async Task A_stale_or_missing_revision_is_a_conflict_that_writes_nothing()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        var options = await CreateSqliteAsync(connection);
        var machineId = await SeedMachineAsync(options, BusinessA);
        await WriteAsync(options, BusinessA, Write(machineId, MachineFeedbackLinkChange.Enabled, null, "Gym foyer"));

        // A second "create" (the caller saw no link) and a revision that is not the current one.
        var secondCreate = await WriteAsync(
            options, BusinessA, Write(machineId, MachineFeedbackLinkChange.Enabled, null, "Other"));
        var stale = await WriteAsync(
            options, BusinessA, Write(machineId, MachineFeedbackLinkChange.Disabled, 7));

        Assert.Equal(MachineFeedbackLinkWriteOutcome.Conflict, secondCreate.Outcome);
        Assert.Equal(MachineFeedbackLinkWriteOutcome.Conflict, stale.Outcome);
        Assert.Equal(MachineFeedbackLinkPolicy.StaleRevisionRefusal, stale.Refusal);
        Assert.Equal(1, stale.Link!.Revision);

        var stored = Assert.Single(await AllLinksAsync(options));
        Assert.Equal(("Gym foyer", true, 1), (stored.PublicLabel, stored.IsEnabled, stored.Revision));

        // And a disable or rotate of a machine with no link at all, presenting "no link", is refused.
        var other = await SeedMachineAsync(options, BusinessA, "Other");
        Assert.Equal(
            MachineFeedbackLinkPolicy.NoLinkToDisableRefusal,
            (await WriteAsync(options, BusinessA, Write(other, MachineFeedbackLinkChange.Disabled, null))).Refusal);
        Assert.Equal(
            MachineFeedbackLinkPolicy.NoLinkToRotateRefusal,
            (await WriteAsync(options, BusinessA, Write(other, MachineFeedbackLinkChange.Rotated, null))).Refusal);
    }

    [Fact]
    public async Task Disabling_keeps_the_token_and_enabling_again_revives_the_same_sticker_with_a_new_label()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        var options = await CreateSqliteAsync(connection);
        var machineId = await SeedMachineAsync(options, BusinessA);
        var token = MachineFeedbackLinkPolicy.NewToken();
        await WriteAsync(options, BusinessA, Write(machineId, MachineFeedbackLinkChange.Enabled, null, "Gym foyer", token));

        var disabled = await WriteAsync(options, BusinessA, Write(machineId, MachineFeedbackLinkChange.Disabled, 1));
        Assert.Equal(
            (MachineFeedbackLinkState.Disabled, token, (int?)2, false),
            (disabled.Link!.State, disabled.Link.Token, disabled.Link.Revision, disabled.Link.IsUsable));

        var enabled = await WriteAsync(
            options, BusinessA, Write(machineId, MachineFeedbackLinkChange.Enabled, 2, "Gym foyer, level 2"));
        Assert.Equal(
            (MachineFeedbackLinkState.Enabled, token, "Gym foyer, level 2", (int?)3),
            (enabled.Link!.State, enabled.Link.Token, enabled.Link.PublicLabel, enabled.Link.Revision));

        Assert.Single(await AllLinksAsync(options));
    }

    [Fact]
    public async Task Rotating_retires_the_old_token_keeping_only_its_hash_and_issues_a_new_one()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        var options = await CreateSqliteAsync(connection);
        var machineId = await SeedMachineAsync(options, BusinessA);
        var oldToken = MachineFeedbackLinkPolicy.NewToken();
        var newToken = MachineFeedbackLinkPolicy.NewToken();
        await WriteAsync(options, BusinessA, Write(machineId, MachineFeedbackLinkChange.Enabled, null, "Gym foyer", oldToken));
        await WriteAsync(options, BusinessA, Write(machineId, MachineFeedbackLinkChange.Disabled, 1));

        var rotatedAt = At.AddHours(1);
        var rotated = await WriteAsync(
            options, BusinessA, Write(machineId, MachineFeedbackLinkChange.Rotated, 2, token: newToken, at: rotatedAt));

        // The new link keeps the label and the on/off state, and the revision keeps counting.
        Assert.Equal(
            (MachineFeedbackLinkState.Disabled, newToken, "Gym foyer", (int?)3),
            (rotated.Link!.State, rotated.Link.Token, rotated.Link.PublicLabel, rotated.Link.Revision));

        var links = await AllLinksAsync(options);
        Assert.Equal(2, links.Count);
        var retired = links[0];
        Assert.Null(retired.Token);
        Assert.Equal(MachineFeedbackLinkPolicy.HashToken(oldToken), retired.TokenHash);
        Assert.Equal(rotatedAt, retired.RetiredAtUtc);
        var current = links[1];
        Assert.Equal((newToken, (DateTime?)null), (current.Token, current.RetiredAtUtc));
        Assert.Equal((rotatedAt, (DateTime?)rotatedAt), (current.CreatedAtUtc, current.RotatedAtUtc));

        var view = await GetAsync(options, BusinessA, machineId);
        Assert.Equal(newToken, view!.Token);
    }

    /// <summary>
    /// Issue #1411's lifecycle instants, each at its own clock reading, survive every later
    /// transition: the created instant never moves, the last disabled instant is kept when the link
    /// is turned on again and when its label changes, and a rotation records its own instant on both
    /// rows while carrying the disabled instant forward. Only the last-changed instant follows every
    /// change.
    /// </summary>
    [Fact]
    public async Task The_created_rotated_and_disabled_instants_survive_later_transitions()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        var options = await CreateSqliteAsync(connection);
        var machineId = await SeedMachineAsync(options, BusinessA);

        var createdAt = At;
        var disabledAt = At.AddMinutes(10);
        var reenabledAt = At.AddMinutes(20);
        var relabelledAt = At.AddMinutes(30);
        var secondDisabledAt = At.AddMinutes(40);
        var rotatedAt = At.AddMinutes(50);
        var afterRotationEnabledAt = At.AddMinutes(60);

        await WriteAsync(options, BusinessA, Write(machineId, MachineFeedbackLinkChange.Enabled, null, "Gym foyer", at: createdAt));
        var disabled = await WriteAsync(options, BusinessA, Write(machineId, MachineFeedbackLinkChange.Disabled, 1, at: disabledAt));
        Assert.Equal(
            ((DateTime?)createdAt, (DateTime?)null, (DateTime?)disabledAt, (DateTime?)disabledAt),
            (disabled.Link!.CreatedAtUtc, disabled.Link.RotatedAtUtc, disabled.Link.DisabledAtUtc, disabled.Link.ChangedAtUtc));

        // Turned on again, then relabelled: the disabled instant stays, the created instant stays.
        await WriteAsync(options, BusinessA, Write(machineId, MachineFeedbackLinkChange.Enabled, 2, "Gym foyer", at: reenabledAt));
        var relabelled = await WriteAsync(
            options, BusinessA, Write(machineId, MachineFeedbackLinkChange.Enabled, 3, "Gym foyer, level 2", at: relabelledAt));
        Assert.Equal(
            ((DateTime?)createdAt, (DateTime?)null, (DateTime?)disabledAt, (DateTime?)relabelledAt, MachineFeedbackLinkState.Enabled),
            (relabelled.Link!.CreatedAtUtc, relabelled.Link.RotatedAtUtc, relabelled.Link.DisabledAtUtc, relabelled.Link.ChangedAtUtc, relabelled.Link.State));

        // A later disable replaces it with the newer instant; a rotation while disabled keeps it.
        await WriteAsync(options, BusinessA, Write(machineId, MachineFeedbackLinkChange.Disabled, 4, at: secondDisabledAt));
        var rotated = await WriteAsync(options, BusinessA, Write(machineId, MachineFeedbackLinkChange.Rotated, 5, at: rotatedAt));
        Assert.Equal(
            ((DateTime?)rotatedAt, (DateTime?)rotatedAt, (DateTime?)secondDisabledAt, MachineFeedbackLinkState.Disabled),
            (rotated.Link!.CreatedAtUtc, rotated.Link.RotatedAtUtc, rotated.Link.DisabledAtUtc, rotated.Link.State));

        // Turning the rotated link on keeps both the rotation and the disabled instants.
        await WriteAsync(options, BusinessA, Write(machineId, MachineFeedbackLinkChange.Enabled, 6, "Gym foyer, level 2", at: afterRotationEnabledAt));

        var links = await AllLinksAsync(options);
        Assert.Equal(2, links.Count);
        var retired = links[0];
        Assert.Equal(
            (createdAt, (DateTime?)null, (DateTime?)secondDisabledAt, (DateTime?)rotatedAt, rotatedAt, false),
            (retired.CreatedAtUtc, retired.RotatedAtUtc, retired.DisabledAtUtc, retired.RetiredAtUtc, retired.ChangedAtUtc, retired.IsEnabled));
        var current = links[1];
        Assert.Equal(
            (rotatedAt, (DateTime?)rotatedAt, (DateTime?)secondDisabledAt, (DateTime?)null, afterRotationEnabledAt, true, 7),
            (current.CreatedAtUtc, current.RotatedAtUtc, current.DisabledAtUtc, current.RetiredAtUtc, current.ChangedAtUtc, current.IsEnabled, current.Revision));
        Assert.All(links, link =>
        {
            Assert.Equal(DateTimeKind.Utc, link.CreatedAtUtc.Kind);
            Assert.Equal(DateTimeKind.Utc, link.DisabledAtUtc!.Value.Kind);
        });
        Assert.Equal(DateTimeKind.Utc, current.RotatedAtUtc!.Value.Kind);
    }

    [Fact]
    public async Task An_inactive_machine_cannot_have_its_link_turned_on_and_its_existing_link_is_not_usable()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        var options = await CreateSqliteAsync(connection);
        var machineId = await SeedMachineAsync(options, BusinessA);
        await WriteAsync(options, BusinessA, Write(machineId, MachineFeedbackLinkChange.Enabled, null, "Gym foyer"));

        await using (var db = TestAppDbContext.For(options, BusinessA))
        {
            var machine = await db.Machines.SingleAsync(candidate => candidate.Id == machineId);
            machine.IsActive = false;
            await db.SaveChangesAsync();
        }

        var view = await GetAsync(options, BusinessA, machineId);
        Assert.Equal((MachineFeedbackLinkState.Enabled, false, false), (view!.State, view.MachineIsActive, view.IsUsable));

        var refused = await WriteAsync(
            options, BusinessA, Write(machineId, MachineFeedbackLinkChange.Enabled, 1, "New label"));
        Assert.Equal(MachineFeedbackLinkWriteOutcome.Refused, refused.Outcome);
        Assert.Equal(MachineFeedbackLinkPolicy.InactiveMachineRefusal, refused.Refusal);

        // Turning it off and replacing a compromised token are still allowed.
        Assert.Equal(
            MachineFeedbackLinkWriteOutcome.Succeeded,
            (await WriteAsync(options, BusinessA, Write(machineId, MachineFeedbackLinkChange.Rotated, 1))).Outcome);
        Assert.Equal(
            MachineFeedbackLinkWriteOutcome.Succeeded,
            (await WriteAsync(options, BusinessA, Write(machineId, MachineFeedbackLinkChange.Disabled, 2))).Outcome);
    }

    [Fact]
    public async Task Renaming_the_machine_keeps_its_token()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        var options = await CreateSqliteAsync(connection);
        var machineId = await SeedMachineAsync(options, BusinessA);
        var token = MachineFeedbackLinkPolicy.NewToken();
        await WriteAsync(options, BusinessA, Write(machineId, MachineFeedbackLinkChange.Enabled, null, "Gym foyer", token));

        await using (var db = TestAppDbContext.For(options, BusinessA))
        {
            var attempt = await new EfLocalMachineStore(db).RenameAsync(
                machineId, new LocalMachineWriteFields("Gym foyer - north"), CancellationToken.None);
            Assert.Equal(LocalMachineWriteOutcome.Succeeded, attempt.Outcome);
        }

        Assert.Equal(token, (await GetAsync(options, BusinessA, machineId))!.Token);
    }

    [Fact]
    public async Task Deleting_a_machine_nothing_else_refers_to_also_deletes_its_links()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        var options = await CreateSqliteAsync(connection);
        var machineId = await SeedMachineAsync(options, BusinessA);
        var keptId = await SeedMachineAsync(options, BusinessA, "Kept");
        await WriteAsync(options, BusinessA, Write(machineId, MachineFeedbackLinkChange.Enabled, null, "Gym foyer"));
        await WriteAsync(options, BusinessA, Write(machineId, MachineFeedbackLinkChange.Rotated, 1));
        await WriteAsync(options, BusinessA, Write(keptId, MachineFeedbackLinkChange.Enabled, null, "Kept"));

        await using (var db = TestAppDbContext.For(options, BusinessA))
        {
            var attempt = await new EfLocalMachineStore(db).DeleteAsync(machineId, CancellationToken.None);
            Assert.Equal(LocalMachineWriteOutcome.Succeeded, attempt.Outcome);
        }

        var remaining = Assert.Single(await AllLinksAsync(options));
        Assert.Equal(keptId, remaining.MachineId);
    }

    [Fact]
    public async Task The_database_refuses_a_second_current_link_and_a_link_to_another_businesss_machine()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        var options = await CreateSqliteAsync(connection);
        var machineId = await SeedMachineAsync(options, BusinessA);
        var otherBusinessMachine = await SeedMachineAsync(options, BusinessB);
        await WriteAsync(options, BusinessA, Write(machineId, MachineFeedbackLinkChange.Enabled, null, "Gym foyer"));

        static MachineFeedbackLink Row(int businessId, long machine) => new()
        {
            BusinessId = businessId,
            MachineId = machine,
            Token = null,
            TokenHash = MachineFeedbackLinkPolicy.HashToken(MachineFeedbackLinkPolicy.NewToken()),
            PublicLabel = "Raw",
            IsEnabled = true,
            Revision = 1,
            CreatedAtUtc = At,
            ChangedAtUtc = At,
            ChangedByDirectoryTenantId = "t",
            ChangedByObjectId = "o",
        };

        await using (var db = TestAppDbContext.Unrestricted(options))
        {
            db.MachineFeedbackLinks.Add(Row(BusinessA, machineId));
            await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        }

        await using (var db = TestAppDbContext.Unrestricted(options))
        {
            db.MachineFeedbackLinks.Add(Row(BusinessA, otherBusinessMachine));
            await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        }
    }

    [Fact]
    public async Task A_read_only_support_session_can_read_the_link_but_cannot_change_it()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        var options = await CreateSqliteAsync(connection);
        var machineId = await SeedMachineAsync(options, BusinessA);
        await WriteAsync(options, BusinessA, Write(machineId, MachineFeedbackLinkChange.Enabled, null, "Gym foyer"));

        await using var db = TestAppDbContext.SupportSession(options, BusinessA);
        var store = new EfMachineFeedbackLinkStore(db);

        Assert.Equal("Gym foyer", (await store.GetAsync(machineId, CancellationToken.None))!.PublicLabel);
        await Assert.ThrowsAsync<SupportSessionReadOnlyException>(() =>
            store.WriteAsync(Write(machineId, MachineFeedbackLinkChange.Disabled, 1), CancellationToken.None));

        var stored = Assert.Single(await AllLinksAsync(options));
        Assert.Equal((true, 1), (stored.IsEnabled, stored.Revision));
    }
}
