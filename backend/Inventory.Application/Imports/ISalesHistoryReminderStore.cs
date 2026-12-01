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
    /// Credits a finished background sales history import (issue #1304) as the first fully
    /// successful one, once its cost work is durably done, unless a first import is already recorded.
    /// Answers whether this call is the one that recorded it.
    ///
    /// <para><strong>What "durably done" means here.</strong> A history job stages its cost replays
    /// as pending rebuild rows and leaves them to the existing drain, so a job recorded Completed has
    /// committed its sales but not necessarily its costs. The job is credited only once no pending
    /// rebuild of the business recorded at or before the job's finish instant remains: a pending row
    /// is removed only in the transaction that saves its rebuilt costs, and a row recorded after the
    /// finish instant cannot hold the job's work, so that is exactly "every replay the job staged has
    /// been run and saved". It is deliberately conservative: an older replay of another product that
    /// is still pending, or keeps failing, holds the credit back too.</para>
    ///
    /// <para><strong>Its evidence is durable already.</strong> The Completed job row, its counts and
    /// its stored submitter are what is credited, so nothing is lost if the process stops between the
    /// job's completion and this call: whichever call comes next - the next drain, the next job, or
    /// the next read of the reminder - credits it. The earliest such job is the one credited, with its
    /// own submitter; a job whose submitter cannot be read is passed over, never credited to anybody
    /// else. The instant recorded is <paramref name="settledAtUtc"/>, the moment the success was
    /// confirmed.</para>
    ///
    /// <para>A read-only support session records nothing and is not refused: this is called from
    /// reads and drains, which must not fail for it.</para>
    /// </summary>
    Task<bool> SettleCompletedHistoryImportAsync(DateTime settledAtUtc, CancellationToken cancellationToken);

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
