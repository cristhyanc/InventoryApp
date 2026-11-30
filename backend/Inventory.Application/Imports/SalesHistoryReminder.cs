using Inventory.Application.Nayax;
using Inventory.Application.Subscriptions;
using Inventory.Application.Tenancy;
using Inventory.Application.Time;
using Inventory.Domain.Subscriptions;
using Inventory.Domain.Tenancy;

namespace Inventory.Application.Imports;

/// <summary>
/// The <c>GET api/imports/sales-history-reminder</c> answer (issue #1354): the server's eligibility
/// for the Dashboard's "Import your Nayax sales history" reminder, plus the two facts it is decided
/// on - when each was recorded and by whom. It is the caller's own business's facts only, and only
/// an Owner or Manager (<c>Imports.Run</c>) is answered at all.
/// </summary>
/// <param name="Shown">
/// The server's eligibility alone. The Dashboard also checks the member's capability, menu visibility
/// and support session before it shows anything.
/// </param>
/// <param name="FirstSalesImportAtUtc">When the first fully successful sales file import was recorded.</param>
/// <param name="FirstSalesImportBy">The member who ran it, or <see langword="null"/> before it.</param>
/// <param name="DismissedAtUtc">When the reminder was dismissed for the business.</param>
/// <param name="DismissedBy">The member who dismissed it, or <see langword="null"/> before that.</param>
public sealed record SalesHistoryReminderState(
    bool Shown,
    DateTime? FirstSalesImportAtUtc,
    SalesHistoryReminderActor? FirstSalesImportBy,
    DateTime? DismissedAtUtc,
    SalesHistoryReminderActor? DismissedBy);

/// <summary>
/// A member as the reminder's facts record them: the directory tenant and object ids of the signed-in
/// identity, the same pair every other audit fact in the application is recorded with.
/// </summary>
public sealed record SalesHistoryReminderActor(string DirectoryTenantId, string ObjectId)
{
    /// <summary>The response form of <paramref name="actor"/>, or <see langword="null"/> for none.</summary>
    public static SalesHistoryReminderActor? From(ActorIdentity? actor) =>
        actor is null ? null : new(actor.DirectoryTenantId, actor.ObjectId);
}

/// <summary>
/// Records a business's first fully successful Nayax sales file import (issue #1354). Both sales file
/// imports call it, and only once their work is durably done: the uploaded import after its cost
/// rebuild and the save of the rebuilt costs; the background history import once its job is recorded
/// as finished <em>and</em> the cost replays it staged have been run and saved by the drain - which is
/// why the history import asks for a settlement rather than recording its submitter outright. The
/// writes are the store's set-once statements, so calling them after every successful import is safe
/// and only the first one is kept.
/// </summary>
public interface IFirstSalesImportRecorder
{
    /// <summary>
    /// Records the import as the current request's member's. A request whose member cannot be
    /// identified records nothing, so the reminder stays rather than being credited to nobody.
    /// </summary>
    Task RecordForCurrentActorAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Credits the earliest finished background history import whose cost work is durably done, to
    /// the member who submitted it (see
    /// <see cref="ISalesHistoryReminderStore.SettleCompletedHistoryImportAsync"/>).
    /// </summary>
    Task SettleCompletedHistoryImportAsync(CancellationToken cancellationToken);
}

/// <inheritdoc cref="IFirstSalesImportRecorder"/>
public sealed class FirstSalesImportRecorder : IFirstSalesImportRecorder
{
    private readonly ISalesHistoryReminderStore _store;
    private readonly IAuthenticatedActorAccessor _actors;
    private readonly IClock _clock;

    public FirstSalesImportRecorder(
        ISalesHistoryReminderStore store, IAuthenticatedActorAccessor actors, IClock clock)
    {
        _store = store;
        _actors = actors;
        _clock = clock;
    }

    /// <inheritdoc />
    public Task RecordForCurrentActorAsync(CancellationToken cancellationToken)
    {
        var actor = _actors.GetCurrentActor().Actor;

        return actor is null
            ? Task.CompletedTask
            : _store.RecordFirstSalesImportAsync(actor, _clock.UtcNow, cancellationToken);
    }

    /// <inheritdoc />
    public Task SettleCompletedHistoryImportAsync(CancellationToken cancellationToken) =>
        _store.SettleCompletedHistoryImportAsync(_clock.UtcNow, cancellationToken);
}

/// <summary>
/// Reads whether the Dashboard should remind this business to import its Nayax sales history
/// (issue #1354). <see cref="SalesHistoryReminderState.Shown"/> is true only while all four hold: the
/// business has a Nayax connection, its plan includes <see cref="PlanFeature.SalesFileImport"/> (the
/// upload is plan-locked otherwise, so the reminder would point at a page that refuses it), no first
/// sales file import is recorded, and nobody has dismissed it.
///
/// <para>Before reading, it settles a finished background history import whose cost work is done
/// but which nothing has credited yet - a process stopped between the job's completion and its
/// settlement, say. The settlement is the store's own set-once statement, so this changes only a
/// fact that is already true, and a read-only support session writes nothing. A settlement that
/// fails does not fail the read: it answers from the stored facts, and the next drain, job or read
/// settles it.</para>
/// </summary>
public sealed class GetSalesHistoryReminder
{
    private readonly ISalesHistoryReminderStore _store;
    private readonly INayaxConnectionStore _connections;
    private readonly CurrentPlan _plan;
    private readonly IClock _clock;

    public GetSalesHistoryReminder(
        ISalesHistoryReminderStore store, INayaxConnectionStore connections, CurrentPlan plan, IClock clock)
    {
        _store = store;
        _connections = connections;
        _plan = plan;
        _clock = clock;
    }

    public async Task<SalesHistoryReminderState> Handle(CancellationToken cancellationToken)
    {
        try
        {
            await _store.SettleCompletedHistoryImportAsync(_clock.UtcNow, cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            // Deliberately not rethrown: a settlement that could not be written changes no fact, its
            // evidence stays on the Completed job, and the next drain, job or read settles it. The
            // read answers from the facts as they stand.
        }

        var facts = await _store.GetAsync(cancellationToken);

        var shown = facts.FirstSalesImportAtUtc is null
            && facts.DismissedAtUtc is null
            && await _connections.FindAsync(cancellationToken) is not null
            && await _plan.AllowsAsync(PlanFeature.SalesFileImport, cancellationToken);

        return new SalesHistoryReminderState(
            shown,
            facts.FirstSalesImportAtUtc,
            SalesHistoryReminderActor.From(facts.FirstSalesImportBy),
            facts.DismissedAtUtc,
            SalesHistoryReminderActor.From(facts.DismissedBy));
    }
}

/// <summary>
/// "Don't remind me" (issue #1354): dismisses the sales history reminder for the whole business. The
/// first dismissal is kept; a repeat, or one racing it, changes nothing and still succeeds. A support
/// session is read-only and is refused before anything is written.
/// </summary>
public sealed class DismissSalesHistoryReminder
{
    private readonly ISalesHistoryReminderStore _store;
    private readonly IAuthenticatedActorAccessor _actors;
    private readonly IClock _clock;

    public DismissSalesHistoryReminder(
        ISalesHistoryReminderStore store, IAuthenticatedActorAccessor actors, IClock clock)
    {
        _store = store;
        _actors = actors;
        _clock = clock;
    }

    public async Task Handle(CancellationToken cancellationToken)
    {
        var result = _actors.GetCurrentActor();
        var actor = result.Actor
            ?? throw new BusinessAccessDeniedException(
                result.DenialReason ?? BusinessAccessDenialReason.UnidentifiableActor);

        await _store.DismissAsync(actor, _clock.UtcNow, cancellationToken);
    }
}
