using Inventory.Application.Imports;
using Inventory.Domain.Tenancy;

namespace InventoryApi.Tests.Application.Imports;

/// <summary>
/// An <see cref="IFirstSalesImportRecorder"/> that records nothing in any database and only counts
/// what the import asked of it (issue #1354), for the import cases whose subject is something else.
/// The cases about the first-import fact itself use the real recorder over the real store.
/// </summary>
internal sealed class RecordingFirstSalesImportRecorder : IFirstSalesImportRecorder
{
    /// <summary>How many times the import recorded a first import for the request's member.</summary>
    public int ForCurrentActor { get; private set; }

    /// <summary>The submitters a background job credited, in order.</summary>
    public List<ActorIdentity> ForActors { get; } = [];

    public Task RecordForCurrentActorAsync(CancellationToken cancellationToken)
    {
        ForCurrentActor++;
        return Task.CompletedTask;
    }

    public Task RecordAsync(ActorIdentity importedBy, CancellationToken cancellationToken)
    {
        ForActors.Add(importedBy);
        return Task.CompletedTask;
    }
}
