#nullable enable

using Inventory.Application.Products;
using Inventory.Domain.Products;

namespace InventoryApi.Tests.Application.Products;

/// <summary>
/// An in-memory stand-in for the batch reorder-settings port: a set of stored products, the rules the
/// real adapter applies inside its write transaction, and a record of what the use case asked for.
///
/// It applies <see cref="BulkProductReorderSettingsPolicy"/> itself rather than a copy of it - the
/// availability refusal, the expected-value comparison and the "did anything change?" rule - because
/// the real adapter does exactly that, and a fake that decided any of them differently would let a
/// use-case test pass while the shipped behaviour differed.
/// </summary>
public sealed class FakeBulkProductReorderSettingsStore : IBulkProductReorderSettingsStore
{
    private readonly Dictionary<long, ProductReorderSettingsFacts> _stored;

    public FakeBulkProductReorderSettingsStore(params ProductReorderSettingsFacts[] stored) =>
        _stored = stored.ToDictionary(product => product.ProductId);

    /// <summary>Every stored product's settings, by product id.</summary>
    public IReadOnlyDictionary<long, ProductReorderSettingsFacts> Stored => _stored;

    /// <summary>The lines of the last call, or <see langword="null"/> if it was never reached.</summary>
    public IReadOnlyList<ProductReorderSettingsLine>? LastLines { get; private set; }

    /// <summary>The instant the last call was given to stamp.</summary>
    public DateTime? LastUpdatedAtUtc { get; private set; }

    public int CallCount { get; private set; }

    /// <summary>
    /// What happens after the call is made and before its read, so a test can stage a change that
    /// commits between the client's read and this write - which is what the real adapter's
    /// <c>BEGIN IMMEDIATE</c> transaction turns into a refusal.
    /// </summary>
    public Action? BeforeRead { get; set; }

    public Task<BulkProductReorderSettingsResult> ApplyAsync(
        IReadOnlyList<ProductReorderSettingsLine> lines,
        DateTime updatedAtUtc,
        CancellationToken cancellationToken)
    {
        CallCount++;
        LastLines = lines;
        LastUpdatedAtUtc = updatedAtUtc;

        BeforeRead?.Invoke();

        var unavailable = BulkProductReorderSettingsPolicy.ValidateAgainstState(lines, _stored);
        if (!unavailable.IsEmpty)
        {
            return Task.FromResult(BulkProductReorderSettingsResult.Refused(unavailable));
        }

        var conflicts = BulkProductReorderSettingsPolicy.Conflicts(lines, _stored);
        if (conflicts.Count > 0)
        {
            return Task.FromResult(BulkProductReorderSettingsResult.Conflicted(conflicts));
        }

        var changed = 0;
        foreach (var line in lines)
        {
            if (!BulkProductReorderSettingsPolicy.IsChanged(line, _stored[line.ProductId])) continue;

            _stored[line.ProductId] = new ProductReorderSettingsFacts(
                line.ProductId, line.LowStockThreshold, line.RestockTo);
            changed++;
        }

        return Task.FromResult(BulkProductReorderSettingsResult.Applied(changed));
    }

    /// <summary>Writes one stored product's settings, as another caller committing in between would.</summary>
    public void SetStored(long productId, int lowStockThreshold, int restockTo) =>
        _stored[productId] = new ProductReorderSettingsFacts(productId, lowStockThreshold, restockTo);

    /// <summary>Takes one product out of reach, as a retirement or a delete would.</summary>
    public void Remove(long productId) => _stored.Remove(productId);
}
