using Inventory.Application.Machines.FeedbackLinks;
using Inventory.Domain.Machines;
using Inventory.Domain.Tenancy;
using InventoryApi.Tests.Application.Gst;
using InventoryApi.Tests.Application.Tenancy;
using InventoryApi.Tests.Application.Time;
using Xunit;

namespace InventoryApi.Tests.Application.Machines;

/// <summary>The use case of issue #1411: label validation, what reaches the store, and the audit event.</summary>
public class ChangeMachineFeedbackLinkTests
{
    private const string Tenant = "11111111-1111-1111-1111-111111111111";
    private const string ObjectId = "22222222-2222-2222-2222-222222222222";

    private static readonly DateTime Now = new(2026, 12, 15, 1, 0, 0, DateTimeKind.Utc);

    private static ActorIdentity Actor()
    {
        Assert.True(ActorIdentity.TryCreate(Tenant, ObjectId, out var actor));
        return actor!;
    }

    private static (ChangeMachineFeedbackLink UseCase, RecordingStore Store, RecordingAudit Audit) Create()
    {
        var store = new RecordingStore();
        var audit = new RecordingAudit();
        var useCase = new ChangeMachineFeedbackLink(
            store,
            new FakeCurrentBusinessProvider(7),
            FakeAuthenticatedActorAccessor.Identified(Actor()),
            audit,
            new FakeClock(Now));
        return (useCase, store, audit);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("  ")]
    public async Task A_blank_label_is_refused_before_the_store_is_called(string? label)
    {
        var (useCase, store, audit) = Create();

        var attempt = await useCase.Enable(5, label, null, CancellationToken.None);

        Assert.Equal(MachineFeedbackLinkWriteOutcome.Refused, attempt.Outcome);
        Assert.Equal(MachineFeedbackLinkPolicy.PublicLabelRequiredMessage, attempt.Refusal);
        Assert.Empty(store.Writes);
        Assert.Empty(audit.Entries);
    }

    [Fact]
    public async Task Enabling_passes_the_trimmed_label_a_fresh_token_the_actor_and_the_clock_to_the_store()
    {
        var (useCase, store, _) = Create();

        await useCase.Enable(5, "  Gym foyer  ", 3, CancellationToken.None);

        var write = Assert.Single(store.Writes);
        Assert.Equal(
            (5L, MachineFeedbackLinkChange.Enabled, (int?)3, "Gym foyer", Now),
            (write.MachineId, write.Change, write.ExpectedRevision, write.PublicLabel, write.AtUtc));
        Assert.Equal(MachineFeedbackLinkPolicy.TokenLength, write.NewToken.Length);
        Assert.Equal(ObjectId, write.Actor.ObjectId);
    }

    [Fact]
    public async Task A_committed_change_is_audited_without_the_token_or_the_label()
    {
        var (useCase, store, audit) = Create();
        store.Next = MachineFeedbackLinkWriteAttempt.Succeeded(new MachineFeedbackLinkView(
            5, true, MachineFeedbackLinkState.Disabled, "secret-token", "Gym foyer", 4, false, Now, Now, Now, Now));

        await useCase.Rotate(5, 3, CancellationToken.None);

        var entry = Assert.Single(audit.Entries);
        Assert.Equal(
            (Tenant, ObjectId, 7, 5L, MachineFeedbackLinkChange.Rotated, 4, Now),
            (entry.ActorDirectoryTenantId, entry.ActorObjectId, entry.BusinessId, entry.MachineId, entry.Change, entry.Revision, entry.OccurredAtUtc));
        Assert.DoesNotContain("secret-token", entry.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("Gym foyer", entry.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_refused_or_conflicting_change_is_not_audited()
    {
        var (useCase, store, audit) = Create();
        store.Next = MachineFeedbackLinkWriteAttempt.Refused("no");
        await useCase.Disable(5, 1, CancellationToken.None);

        store.Next = MachineFeedbackLinkWriteAttempt.Conflict(
            "stale", new MachineFeedbackLinkView(5, true, MachineFeedbackLinkState.Enabled, "t", "l", 2, true, Now, null, null, Now));
        await useCase.Disable(5, 1, CancellationToken.None);

        Assert.Empty(audit.Entries);
    }

    private sealed class RecordingStore : IMachineFeedbackLinkStore
    {
        public List<MachineFeedbackLinkWrite> Writes { get; } = [];

        public MachineFeedbackLinkWriteAttempt Next { get; set; } = MachineFeedbackLinkWriteAttempt.NotFound();

        public Task<MachineFeedbackLinkView?> GetAsync(long machineId, CancellationToken cancellationToken) =>
            Task.FromResult<MachineFeedbackLinkView?>(null);

        public Task<MachineFeedbackLinkWriteAttempt> WriteAsync(
            MachineFeedbackLinkWrite write, CancellationToken cancellationToken)
        {
            Writes.Add(write);
            return Task.FromResult(Next);
        }
    }

    private sealed class RecordingAudit : IMachineFeedbackLinkAudit
    {
        public List<MachineFeedbackLinkAuditEntry> Entries { get; } = [];

        public void Record(MachineFeedbackLinkAuditEntry entry) => Entries.Add(entry);
    }
}
