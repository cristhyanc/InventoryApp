using Inventory.Application.Machines.FeedbackLinks;
using Inventory.Domain.Machines;
using Inventory.Infrastructure.Data;
using Inventory.Infrastructure.Models;
using Microsoft.EntityFrameworkCore;

namespace Inventory.Infrastructure.Persistence;

/// <summary>
/// The EF adapter of <see cref="IMachineFeedbackLinkStore"/> (issue #1411). Every read and write is
/// an ordinary tenant-owned statement in the caller's own resolved scope: the central query filters
/// narrow it to the caller's business and <see cref="BusinessOwnershipEnforcer"/> stamps it, with no
/// <c>IgnoreQueryFilters</c> and no lease. Writes run inside SQLite's write lock, so the revision
/// comparison and the change are one operation.
/// </summary>
public sealed class EfMachineFeedbackLinkStore : IMachineFeedbackLinkStore
{
    private readonly AppDbContext _db;

    public EfMachineFeedbackLinkStore(AppDbContext db)
    {
        _db = db;
    }

    public async Task<MachineFeedbackLinkView?> GetAsync(long machineId, CancellationToken cancellationToken)
    {
        var machine = await _db.Machines
            .AsNoTracking()
            .Where(candidate => candidate.Id == machineId)
            .Select(candidate => new { candidate.Id, candidate.IsActive })
            .FirstOrDefaultAsync(cancellationToken);
        if (machine is null) return null;

        var current = await CurrentLink(machineId).AsNoTracking().FirstOrDefaultAsync(cancellationToken);
        return View(machine.Id, machine.IsActive, current);
    }

    public async Task<MachineFeedbackLinkWriteAttempt> WriteAsync(
        MachineFeedbackLinkWrite write, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(write);

        await using var transaction = await SqliteWriteLockTransaction.BeginAsync(_db, cancellationToken);

        var machine = await _db.Machines
            .AsNoTracking()
            .Where(candidate => candidate.Id == write.MachineId)
            .Select(candidate => new { candidate.Id, candidate.IsActive })
            .FirstOrDefaultAsync(cancellationToken);
        if (machine is null) return MachineFeedbackLinkWriteAttempt.NotFound();

        var current = await CurrentLink(write.MachineId).FirstOrDefaultAsync(cancellationToken);

        // Returned without committing: nothing was written, and the transaction's disposal ends it.
        if (write.ExpectedRevision != current?.Revision)
        {
            return MachineFeedbackLinkWriteAttempt.Conflict(
                MachineFeedbackLinkPolicy.StaleRevisionRefusal,
                View(machine.Id, machine.IsActive, current));
        }

        MachineFeedbackLink result;
        switch (write.Change)
        {
            case MachineFeedbackLinkChange.Enabled:
                if (!machine.IsActive)
                    return MachineFeedbackLinkWriteAttempt.Refused(MachineFeedbackLinkPolicy.InactiveMachineRefusal);

                if (current is null)
                {
                    result = NewLink(write, write.PublicLabel!, isEnabled: true, revision: 1);
                    _db.MachineFeedbackLinks.Add(result);
                }
                else
                {
                    current.PublicLabel = write.PublicLabel!;
                    current.IsEnabled = true;
                    Touch(current, write);
                    result = current;
                }

                await _db.SaveChangesAsync(cancellationToken);
                break;

            case MachineFeedbackLinkChange.Disabled:
                if (current is null)
                    return MachineFeedbackLinkWriteAttempt.Refused(MachineFeedbackLinkPolicy.NoLinkToDisableRefusal);

                current.IsEnabled = false;
                current.DisabledAtUtc = write.AtUtc;
                Touch(current, write);
                result = current;
                await _db.SaveChangesAsync(cancellationToken);
                break;

            case MachineFeedbackLinkChange.Rotated:
                if (current is null)
                    return MachineFeedbackLinkWriteAttempt.Refused(MachineFeedbackLinkPolicy.NoLinkToRotateRefusal);

                // Retired first, in its own statement, so the "one current link per machine" index
                // never sees two current rows. The retired row keeps only the token's hash.
                var nextRevision = current.Revision + 1;
                current.RetiredAtUtc = write.AtUtc;
                current.Token = null;
                current.ChangedAtUtc = write.AtUtc;
                current.ChangedByDirectoryTenantId = write.Actor.DirectoryTenantId;
                current.ChangedByObjectId = write.Actor.ObjectId;
                await _db.SaveChangesAsync(cancellationToken);

                // The new token carries the old one's on/off state and its last disabled instant, so
                // a rotation never erases when the link was turned off.
                result = NewLink(write, current.PublicLabel, current.IsEnabled, nextRevision);
                result.RotatedAtUtc = write.AtUtc;
                result.DisabledAtUtc = current.DisabledAtUtc;
                _db.MachineFeedbackLinks.Add(result);
                await _db.SaveChangesAsync(cancellationToken);
                break;

            default:
                throw new ArgumentOutOfRangeException(nameof(write), write.Change, "Unknown feedback link change.");
        }

        await transaction.CommitAsync(cancellationToken);
        return MachineFeedbackLinkWriteAttempt.Succeeded(View(machine.Id, machine.IsActive, result));
    }

    private IQueryable<MachineFeedbackLink> CurrentLink(long machineId) =>
        _db.MachineFeedbackLinks.Where(link => link.MachineId == machineId && link.RetiredAtUtc == null);

    private static MachineFeedbackLink NewLink(
        MachineFeedbackLinkWrite write, string publicLabel, bool isEnabled, int revision) =>
        new()
        {
            MachineId = write.MachineId,
            Token = write.NewToken,
            TokenHash = MachineFeedbackLinkPolicy.HashToken(write.NewToken),
            PublicLabel = publicLabel,
            IsEnabled = isEnabled,
            Revision = revision,
            CreatedAtUtc = write.AtUtc,
            ChangedAtUtc = write.AtUtc,
            ChangedByDirectoryTenantId = write.Actor.DirectoryTenantId,
            ChangedByObjectId = write.Actor.ObjectId,
        };

    private static void Touch(MachineFeedbackLink link, MachineFeedbackLinkWrite write)
    {
        link.Revision++;
        link.ChangedAtUtc = write.AtUtc;
        link.ChangedByDirectoryTenantId = write.Actor.DirectoryTenantId;
        link.ChangedByObjectId = write.Actor.ObjectId;
    }

    private static MachineFeedbackLinkView View(long machineId, bool machineIsActive, MachineFeedbackLink? link)
    {
        if (link is null)
        {
            return new MachineFeedbackLinkView(
                machineId, machineIsActive, MachineFeedbackLinkState.None, null, null, null, false,
                null, null, null, null);
        }

        var state = link.IsEnabled ? MachineFeedbackLinkState.Enabled : MachineFeedbackLinkState.Disabled;
        return new MachineFeedbackLinkView(
            machineId,
            machineIsActive,
            state,
            link.Token,
            link.PublicLabel,
            link.Revision,
            MachineFeedbackLinkPolicy.IsUsable(link.IsEnabled, link.RetiredAtUtc is not null, machineIsActive),
            link.CreatedAtUtc,
            link.RotatedAtUtc,
            link.DisabledAtUtc,
            link.ChangedAtUtc);
    }
}
