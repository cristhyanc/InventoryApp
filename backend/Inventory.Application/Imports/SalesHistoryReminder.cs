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
/// on. Who recorded each fact stays on the server: the response carries only when.
/// </summary>
/// <param name="Shown">
/// The server's eligibility alone. The Dashboard also checks the member's capability, menu visibility
/// and support session before it shows anything.
/// </param>
/// <param name="FirstSalesImportAtUtc">When the first fully successful sales file import finished.</param>
/// <param name="DismissedAtUtc">When the reminder was dismissed for the business.</param>
public sealed record SalesHistoryReminderState(
    bool Shown,
    DateTime? FirstSalesImportAtUtc,
    DateTime? DismissedAtUtc);

/// <summary>
/// Records a business's first fully successful Nayax sales file import (issue #1354). Both sales file
/// imports call it, and only once their work is durably done: the uploaded import after its cost
/// rebuild and the save of the rebuilt costs, the background history import after its job is recorded
/// as finished. The write itself is the store's set-once statement, so calling it after every
/// successful import is safe and only the first one is kept.
/// </summary>
public interface IFirstSalesImportRecorder
{
    /// <summary>
    /// Records the import as the current request's member's. A request whose member cannot be
    /// identified records nothing, so the reminder stays rather than being credited to nobody.
    /// </summary>
    Task RecordForCurrentActorAsync(CancellationToken cancellationToken);

    /// <summary>Records the import as <paramref name="importedBy"/>'s - the background job's submitter.</summary>
    Task RecordAsync(ActorIdentity importedBy, CancellationToken cancellationToken);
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

        return actor is null ? Task.CompletedTask : RecordAsync(actor, cancellationToken);
    }

    /// <inheritdoc />
    public Task RecordAsync(ActorIdentity importedBy, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(importedBy);

        return _store.RecordFirstSalesImportAsync(importedBy, _clock.UtcNow, cancellationToken);
    }
}

/// <summary>
/// Reads whether the Dashboard should remind this business to import its Nayax sales history
/// (issue #1354). <see cref="SalesHistoryReminderState.Shown"/> is true only while all four hold: the
/// business has a Nayax connection, its plan includes <see cref="PlanFeature.SalesFileImport"/> (the
/// upload is plan-locked otherwise, so the reminder would point at a page that refuses it), no first
/// sales file import is recorded, and nobody has dismissed it.
/// </summary>
public sealed class GetSalesHistoryReminder
{
    private readonly ISalesHistoryReminderStore _store;
    private readonly INayaxConnectionStore _connections;
    private readonly CurrentPlan _plan;

    public GetSalesHistoryReminder(
        ISalesHistoryReminderStore store, INayaxConnectionStore connections, CurrentPlan plan)
    {
        _store = store;
        _connections = connections;
        _plan = plan;
    }

    public async Task<SalesHistoryReminderState> Handle(CancellationToken cancellationToken)
    {
        var facts = await _store.GetAsync(cancellationToken);

        var shown = facts.FirstSalesImportAtUtc is null
            && facts.DismissedAtUtc is null
            && await _connections.FindAsync(cancellationToken) is not null
            && await _plan.AllowsAsync(PlanFeature.SalesFileImport, cancellationToken);

        return new SalesHistoryReminderState(shown, facts.FirstSalesImportAtUtc, facts.DismissedAtUtc);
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
