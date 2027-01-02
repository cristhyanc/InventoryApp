using Inventory.Application.Feedback.Inbox;
using Inventory.Domain.Feedback;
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
/// An operator reopening a feedback item at the same moment the daily erasure is clearing its reply
/// address (issue #1434). "Erase what is due, and keep what has been reopened" is a check-then-write
/// rule, and AGENTS.md requires a regression test for a change that lands between the read and the
/// mutation.
///
/// <para>It runs against a real SQLite <strong>file</strong> with one connection per caller, because a
/// shared in-memory database is one connection and cannot have two writers. Both operations take the
/// same <c>BEGIN IMMEDIATE</c> write lock (<see cref="SqliteWriteLockTransaction"/>), so one of them
/// waits for the other and there is no interleaving in which the erasure reads an item as due, the
/// reopen commits, and the erasure then clears an address the reopen was supposed to keep. That is the
/// dangerous direction, because an erased address cannot be put back.</para>
/// </summary>
public class FeedbackReplyEmailRetentionConcurrencyTests : IDisposable
{
    private const int BusinessA = 1;

    private const string Address = "customer@example.com";

    private static readonly DateTime Now = new(2027, 3, 20, 9, 41, 17, DateTimeKind.Utc);

    private static readonly DateTime Cutoff = CustomerFeedbackRetentionPolicy.ReplyEmailCutoffUtc(Now);

    private static readonly DateTime Received = new(2026, 12, 17, 1, 0, 0, DateTimeKind.Utc);

    private readonly string _databasePath =
        Path.Combine(Path.GetTempPath(), $"inventory-feedback-retention-{Guid.NewGuid():N}.db");

    private readonly string _connectionString;

    public FeedbackReplyEmailRetentionConcurrencyTests()
    {
        _connectionString = new SqliteConnectionStringBuilder { DataSource = _databasePath }.ToString();

        using var db = TestAppDbContext.Unrestricted(Options());
        db.Database.Migrate();
        db.Businesses.Add(new Business
        {
            Id = BusinessA,
            Name = "Vending Co",
            Status = BusinessStatus.Active,
            CreatedAtUtc = Received,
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

    /// <summary>
    /// A reopen committed <em>before</em> the erasure's own read - the ordinary sequential case - keeps
    /// the address: the erasure finds nothing due, because a reopened item carries no resolved instant.
    /// </summary>
    [Fact]
    public async Task A_reopen_committed_first_keeps_the_address()
    {
        var feedbackId = SeedDueFeedback();

        Assert.Equal(FeedbackWriteOutcome.Succeeded, (await ReopenAsync(feedbackId)).Outcome);

        Assert.Equal(0, await EraseAsync());
        Assert.Equal(Address, await ReplyEmailAsync(feedbackId));
    }

    /// <summary>
    /// Reopening <em>after</em> the erasure brings nothing back: the column is already <c>null</c> and
    /// no status change writes one. The operator's write still succeeds - reopening is always allowed -
    /// and the revision it moves is still the only thing the inbox compares.
    /// </summary>
    [Fact]
    public async Task A_reopen_committed_second_does_not_bring_the_address_back()
    {
        var feedbackId = SeedDueFeedback();

        Assert.Equal(1, await EraseAsync());

        var reopen = await ReopenAsync(feedbackId);
        Assert.Equal(FeedbackWriteOutcome.Succeeded, reopen.Outcome);
        Assert.Null(reopen.Item!.ReplyEmail);
        Assert.Null(await ReplyEmailAsync(feedbackId));
    }

    /// <summary>
    /// The two released together, on two connections. Whichever takes the write lock first, the
    /// outcome is one of exactly two consistent ones and never a third: an erasure that reports
    /// nothing erased must leave the address in place, and one that reports an erasure must have
    /// cleared it. The failure this excludes is the erasure reading the item as due on a snapshot the
    /// reopen has since replaced and clearing the address anyway.
    /// </summary>
    [Fact]
    public async Task A_reopen_racing_the_erasure_never_erases_an_address_it_did_not_see_as_due()
    {
        for (var attempt = 0; attempt < 5; attempt++)
        {
            var feedbackId = SeedDueFeedback();

            var (erased, reopen) = await RaceAsync(EraseAsync, () => ReopenAsync(feedbackId));

            Assert.Equal(FeedbackWriteOutcome.Succeeded, reopen.Outcome);

            var address = await ReplyEmailAsync(feedbackId);
            if (erased == 0)
            {
                // The erasure saw the reopened item, so the address is the customer's to keep.
                Assert.Equal(Address, address);
            }
            else
            {
                // The erasure went first against an item that really was due, and the reopen after it
                // restored nothing.
                Assert.Equal(1, erased);
                Assert.Null(address);
            }

            // Whatever the order, the item itself survives with everything but the address intact.
            await using var reader = TestAppDbContext.Unrestricted(Options());
            var row = await reader.CustomerFeedback.AsNoTracking().SingleAsync(item => item.Id == feedbackId);
            Assert.Equal(("Nice machine", CustomerFeedbackStatus.InProgress), (row.Message, row.Status));
            Assert.Null(row.ResolvedAtUtc);
        }
    }

    private static async Task<(int Erased, FeedbackWriteAttempt Reopen)> RaceAsync(
        Func<Task<int>> erase, Func<Task<FeedbackWriteAttempt>> reopen)
    {
        using var barrier = new Barrier(2);

        var erasing = Task.Run(async () =>
        {
            barrier.SignalAndWait();
            return await erase();
        });
        var reopening = Task.Run(async () =>
        {
            barrier.SignalAndWait();
            return await reopen();
        });

        return (await erasing, await reopening);
    }

    private DbContextOptions<AppDbContext> Options() =>
        new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_connectionString).Options;

    /// <summary>One item, resolved long enough ago that its address is due.</summary>
    private long SeedDueFeedback()
    {
        using var db = TestAppDbContext.For(Options(), BusinessA);

        var machine = new LocalMachine { Name = $"Lobby {Guid.NewGuid():N}", IsActive = true };
        db.Machines.Add(machine);
        db.SaveChanges();

        var token = MachineFeedbackLinkPolicy.NewToken();
        var link = new MachineFeedbackLink
        {
            MachineId = machine.Id,
            Token = token,
            TokenHash = MachineFeedbackLinkPolicy.HashToken(token),
            PublicLabel = "Lobby",
            IsEnabled = true,
            Revision = 1,
            CreatedAtUtc = Received,
            ChangedAtUtc = Received,
            ChangedByDirectoryTenantId = "11111111-1111-1111-1111-111111111111",
            ChangedByObjectId = "22222222-2222-2222-2222-222222222222",
        };
        db.MachineFeedbackLinks.Add(link);
        db.SaveChanges();

        var feedback = new CustomerFeedbackItem
        {
            MachineId = machine.Id,
            LinkId = link.Id,
            ClientRequestId = Guid.NewGuid(),
            Category = CustomerFeedbackCategory.General,
            Message = "Nice machine",
            ReplyEmail = Address,
            ReceivedAtUtc = Received,
            Status = CustomerFeedbackStatus.Resolved,
            ResolvedAtUtc = Now - TimeSpan.FromDays(120),
            StatusChangedAtUtc = Now - TimeSpan.FromDays(120),
            Revision = 1,
        };
        db.CustomerFeedback.Add(feedback);
        db.SaveChanges();
        return feedback.Id;
    }

    /// <summary>The erasure as the daily sweep makes it: its own context over its own connection.</summary>
    private async Task<int> EraseAsync()
    {
        await using var db = TestAppDbContext.For(Options(), BusinessA);
        return await new EfFeedbackReplyEmailRetentionStore(db).EraseRepliesResolvedOnOrBeforeAsync(
            Cutoff, CustomerFeedbackRetentionPolicy.EraseBatchRows, CancellationToken.None);
    }

    /// <summary>The operator's reopen as the inbox makes it, on its own connection.</summary>
    private async Task<FeedbackWriteAttempt> ReopenAsync(long feedbackId)
    {
        Assert.True(
            ActorIdentity.TryCreate(
                "11111111-1111-1111-1111-111111111111",
                "33333333-3333-3333-3333-333333333333",
                out var actor));

        await using var db = TestAppDbContext.For(Options(), BusinessA);
        return await new EfFeedbackInboxStore(db).WriteAsync(
            new FeedbackInboxWrite(feedbackId, 1, CustomerFeedbackStatus.InProgress, null, actor!, Now),
            CancellationToken.None);
    }

    private async Task<string?> ReplyEmailAsync(long feedbackId)
    {
        await using var reader = TestAppDbContext.Unrestricted(Options());
        return (await reader.CustomerFeedback.AsNoTracking().SingleAsync(item => item.Id == feedbackId)).ReplyEmail;
    }
}
