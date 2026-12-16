using Inventory.Application.Tenancy;
using Inventory.Application.Time;
using Inventory.Domain.Machines;
using Inventory.Domain.Tenancy;

namespace Inventory.Application.Machines.FeedbackLinks;

/// <summary>
/// Turns a machine's customer feedback link on (setting its public label), off, or replaces its
/// token (issue #1411). Every write presents the revision the caller saw, so two people editing the
/// same machine cannot overwrite each other; the store re-reads and compares it inside the write's
/// own lock. One audit event is recorded per committed change, with no token and no label.
/// </summary>
public sealed class ChangeMachineFeedbackLink
{
    private readonly IMachineFeedbackLinkStore _store;
    private readonly ICurrentBusinessProvider _currentBusiness;
    private readonly IAuthenticatedActorAccessor _actorAccessor;
    private readonly IMachineFeedbackLinkAudit _audit;
    private readonly IClock _clock;

    public ChangeMachineFeedbackLink(
        IMachineFeedbackLinkStore store,
        ICurrentBusinessProvider currentBusiness,
        IAuthenticatedActorAccessor actorAccessor,
        IMachineFeedbackLinkAudit audit,
        IClock clock)
    {
        _store = store;
        _currentBusiness = currentBusiness;
        _actorAccessor = actorAccessor;
        _audit = audit;
        _clock = clock;
    }

    public Task<MachineFeedbackLinkWriteAttempt> Enable(
        long machineId, string? publicLabel, int? expectedRevision, CancellationToken cancellationToken)
    {
        if (MachineFeedbackLinkPolicy.ValidatePublicLabel(publicLabel) is { } invalid)
            return Task.FromResult(MachineFeedbackLinkWriteAttempt.Refused(invalid));

        return WriteAsync(
            machineId,
            MachineFeedbackLinkChange.Enabled,
            expectedRevision,
            MachineFeedbackLinkPolicy.NormalizePublicLabel(publicLabel!),
            cancellationToken);
    }

    public Task<MachineFeedbackLinkWriteAttempt> Disable(
        long machineId, int? expectedRevision, CancellationToken cancellationToken) =>
        WriteAsync(machineId, MachineFeedbackLinkChange.Disabled, expectedRevision, null, cancellationToken);

    public Task<MachineFeedbackLinkWriteAttempt> Rotate(
        long machineId, int? expectedRevision, CancellationToken cancellationToken) =>
        WriteAsync(machineId, MachineFeedbackLinkChange.Rotated, expectedRevision, null, cancellationToken);

    private async Task<MachineFeedbackLinkWriteAttempt> WriteAsync(
        long machineId,
        MachineFeedbackLinkChange change,
        int? expectedRevision,
        string? publicLabel,
        CancellationToken cancellationToken)
    {
        var businessId = await _currentBusiness.RequireBusinessIdAsync(cancellationToken).ConfigureAwait(false);
        var actor = _actorAccessor.GetCurrentActor().Actor
            ?? throw new BusinessAccessDeniedException(BusinessAccessDenialReason.NotAuthenticated);
        var atUtc = _clock.UtcNow;

        var attempt = await _store
            .WriteAsync(
                new MachineFeedbackLinkWrite(
                    machineId,
                    change,
                    expectedRevision,
                    publicLabel,
                    MachineFeedbackLinkPolicy.NewToken(),
                    actor,
                    atUtc),
                cancellationToken)
            .ConfigureAwait(false);

        // After the commit: a change that was not stored was not made.
        if (attempt is { Outcome: MachineFeedbackLinkWriteOutcome.Succeeded, Link.Revision: { } revision })
        {
            _audit.Record(new MachineFeedbackLinkAuditEntry(
                actor.DirectoryTenantId,
                actor.ObjectId,
                businessId.Value,
                machineId,
                change,
                revision,
                atUtc));
        }

        return attempt;
    }
}
