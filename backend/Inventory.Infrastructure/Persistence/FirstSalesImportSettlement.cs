using Inventory.Application.Tenancy;
using Inventory.Domain.Imports;
using Inventory.Domain.Tenancy;
using Inventory.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace Inventory.Infrastructure.Persistence;

/// <summary>
/// Credits a business's earliest finished background sales history import as its first fully
/// successful sales file import, once every cost replay that job could have staged has been run and
/// saved (issue #1354). The rules are
/// <see cref="Inventory.Application.Imports.ISalesHistoryReminderStore.SettleCompletedHistoryImportAsync"/>'s;
/// this is the one statement that applies them, shared by the reminder's own store and by the
/// inventory-cost drain, the way <see cref="PendingInventoryCostRebuildRecorder"/> is shared by every
/// writer that records a replay.
///
/// <para><strong>Only completions recorded since the fact exists.</strong> A job counts only while
/// <c>CreditsFirstSalesImport</c> is set, which <c>CompleteAsync</c> does in the save that records it
/// Completed. Every job that finished before the upgrade keeps <c>false</c>, so it is never credited
/// and never chosen over a newer job: there is no backfill of old imports (issue #1354's exclusion),
/// while a new job's credit still recovers after an interruption.</para>
///
/// <para><strong>Why the drain calls it.</strong> The drain is what removes a job's pending rebuild
/// rows, so the end of a drain is the moment a job's cost work becomes durably done - calling it
/// there records the fact when it becomes true, rather than whenever somebody next opens the
/// Dashboard.</para>
///
/// <para><strong>One conditional <c>UPDATE</c>.</strong> "No first import recorded yet" and "no
/// pending rebuild at or before the job's finish instant" are both in the statement's own
/// <c>WHERE</c>, so the set-once rule is the database's, exactly as for the uploaded import and the
/// dismissal. The job read before it only chooses which job's submitter and finish instant to put in
/// that statement; it decides nothing on its own.</para>
/// </summary>
internal static class FirstSalesImportSettlement
{
    public static async Task<bool> TrySettleAsync(
        AppDbContext db, DateTime settledAtUtc, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(db);

        if (db.CurrentBusinessId is not { } businessId
            || db.BusinessScope.State == BusinessScopeState.SupportReadOnly)
        {
            return false;
        }

        // A business that already has the fact has nothing to settle; this read keeps every later
        // drain and Dashboard read from asking the jobs table at all.
        var alreadyRecorded = await db.Businesses
            .AsNoTracking()
            .AnyAsync(
                business => business.Id == businessId && business.FirstSalesImportAtUtc != null,
                cancellationToken)
            .ConfigureAwait(false);

        if (alreadyRecorded)
            return false;

        var finished = await db.NayaxSalesHistoryImportJobs
            .AsNoTracking()
            .Where(job => job.BusinessId == businessId
                && job.State == NayaxSalesHistoryImportJobState.Completed
                && job.CreditsFirstSalesImport
                && job.FinishedAtUtc != null
                && (job.Created > 0 || job.Updated > 0))
            .OrderBy(job => job.FinishedAtUtc)
            .ThenBy(job => job.Id)
            .Select(job => new
            {
                FinishedAtUtc = job.FinishedAtUtc!.Value,
                job.UploadedByDirectoryTenantId,
                job.UploadedByObjectId,
            })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        // The earliest job whose submitter is a readable identity. Waiting on it is enough: a later
        // job's pending work includes everything recorded before the earlier one finished, so if the
        // earliest is not yet settled no later one is either.
        foreach (var job in finished)
        {
            if (!ActorIdentity.TryCreate(job.UploadedByDirectoryTenantId, job.UploadedByObjectId, out var submitter))
                continue;

            var finishedAtUtc = job.FinishedAtUtc;

            var updated = await db.Businesses
                .Where(business => business.Id == businessId
                    && business.FirstSalesImportAtUtc == null
                    && !db.PendingInventoryCostRebuilds.Any(row =>
                        row.BusinessId == businessId && row.CreatedAtUtc <= finishedAtUtc))
                .ExecuteUpdateAsync(
                    setters => setters
                        .SetProperty(business => business.FirstSalesImportAtUtc, settledAtUtc)
                        .SetProperty(
                            business => business.FirstSalesImportByDirectoryTenantId,
                            submitter!.DirectoryTenantId)
                        .SetProperty(business => business.FirstSalesImportByObjectId, submitter.ObjectId),
                    cancellationToken)
                .ConfigureAwait(false);

            return updated == 1;
        }

        return false;
    }
}
