using Inventory.Domain.Tenancy;

namespace Inventory.Application.Imports;

/// <summary>
/// The two facts the Dashboard's "Import your Nayax sales history" reminder is decided on (issue
/// #1354), for the caller's own business: when its first Nayax sales file import fully succeeded and
/// who ran it, and when the reminder was dismissed for the whole business and by whom. Each pair is
/// either wholly recorded or wholly empty, and neither is ever changed once recorded.
/// </summary>
/// <param name="FirstSalesImportAtUtc">When the first fully successful sales file import finished.</param>
/// <param name="FirstSalesImportBy">The member who ran it, or <see langword="null"/> before it.</param>
/// <param name="DismissedAtUtc">When an Owner or Manager chose "Don't remind me".</param>
/// <param name="DismissedBy">The member who dismissed it, or <see langword="null"/> before that.</param>
public sealed record SalesHistoryReminderFacts(
    DateTime? FirstSalesImportAtUtc,
    ActorIdentity? FirstSalesImportBy,
    DateTime? DismissedAtUtc,
    ActorIdentity? DismissedBy)
{
    /// <summary>A business with neither fact recorded - every business before issue #1354.</summary>
    public static SalesHistoryReminderFacts None { get; } = new(null, null, null, null);
}

/// <summary>
/// Narrow persistence port for the sales history reminder (issue #1354), implemented by
/// <c>Inventory.Infrastructure.Persistence.EfSalesHistoryReminderStore</c>.
///
/// <para><strong>Both writes are set-once, in the database.</strong> Each is one conditional
/// <c>UPDATE</c> that fills its fields only while they are still empty, never a read followed by a
/// write, so two simultaneous successful imports - or two simultaneous dismissals - keep whichever
/// committed first, and every later call changes nothing. Both write the caller's own business, the
/// one the request or the hosted job resolved, and never one a caller names.</para>
/// </summary>
public interface ISalesHistoryReminderStore
{
    /// <summary>The caller's business's recorded facts; <see cref="SalesHistoryReminderFacts.None"/> when neither is.</summary>
    Task<SalesHistoryReminderFacts> GetAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Records the first fully successful sales file import, unless one is already recorded.
    /// Answers whether this call is the one that recorded it.
    /// </summary>
    Task<bool> RecordFirstSalesImportAsync(
        ActorIdentity importedBy, DateTime importedAtUtc, CancellationToken cancellationToken);

    /// <summary>
    /// Records that the reminder was dismissed for the whole business, unless it already is.
    /// Answers whether this call is the one that recorded it.
    /// </summary>
    /// <exception cref="SupportSessions.SupportSessionReadOnlyException">
    /// The caller is in a read-only support session; nothing is written.
    /// </exception>
    Task<bool> DismissAsync(
        ActorIdentity dismissedBy, DateTime dismissedAtUtc, CancellationToken cancellationToken);
}
