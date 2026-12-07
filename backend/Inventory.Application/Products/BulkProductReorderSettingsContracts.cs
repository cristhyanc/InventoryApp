using Inventory.Domain.Products;

namespace Inventory.Application.Products;

// The batch reorder-settings contracts (issue #1406), owned by the Application layer the way the
// bulk GST rule's are. They are deliberately tiny on the way in: a caller submits the products it
// read and what it wants them to carry, and everything else - whose products these are, which of
// them actually change, and how many did - is the server's own answer.

/// <summary>
/// The batch a client posts to <c>POST /api/products/reorder-settings/bulk</c>: the items to change,
/// and nothing else.
///
/// <para>There is no business here and no field for one (AGENTS.md § Tenant ownership and data
/// isolation), no filter, no search and no page: the products are the ones the items name, and the
/// business is resolved from the authenticated actor's membership.</para>
///
/// <para><see cref="Items"/> is a list of nullable items because that is what the wire can carry:
/// <c>"items": [null]</c> deserializes to a missing element whatever the element type declares, so
/// the contract admits it and <see cref="BulkProductReorderSettingsPolicy"/> refuses it with a
/// <c>400</c> - rather than a non-nullable declaration producing a <c>500</c> on the first read of a
/// property. The whole list is nullable for the same reason: a body carrying no <c>items</c> at all is
/// refused by the same rule that refuses an empty one.</para>
/// </summary>
public sealed record SetBulkProductReorderSettingsRequest(
    IReadOnlyList<ProductReorderSettingsItem?>? Items);

/// <summary>What a batch did, which is the one thing that decides its HTTP answer.</summary>
public enum BulkProductReorderSettingsOutcome
{
    /// <summary>Every item was accepted, and the ones that differed were written.</summary>
    Applied,

    /// <summary>
    /// The request, or at least one of its items, was refused. Nothing was written - a batch changes
    /// every product in it or none of them.
    /// </summary>
    Refused,

    /// <summary>
    /// At least one item's expected values are not the ones the product stores. Nothing was written,
    /// and the conflicting products are named with the values they carry now.
    /// </summary>
    Conflicted,
}

/// <summary>
/// What <see cref="SetBulkProductReorderSettings"/> answers: one of three outcomes with exactly what
/// belongs to it.
///
/// <para><see cref="ChangedCount"/> is the database's own answer - how many products this request
/// actually wrote - rather than the number of items submitted, so a client that resubmits a reviewed
/// catalogue is told how much of it had moved. It is zero on both refusal outcomes, because nothing
/// was written.</para>
/// </summary>
public sealed record BulkProductReorderSettingsResult(
    BulkProductReorderSettingsOutcome Outcome,
    int ChangedCount,
    BulkProductReorderSettingsRejection Rejection,
    IReadOnlyList<ProductReorderSettingsConflict> Conflicts)
{
    public static BulkProductReorderSettingsResult Applied(int changedCount) =>
        new(
            BulkProductReorderSettingsOutcome.Applied,
            changedCount,
            BulkProductReorderSettingsRejection.None,
            []);

    public static BulkProductReorderSettingsResult Refused(
        BulkProductReorderSettingsRejection rejection) =>
        new(BulkProductReorderSettingsOutcome.Refused, 0, rejection, []);

    public static BulkProductReorderSettingsResult Conflicted(
        IReadOnlyList<ProductReorderSettingsConflict> conflicts) =>
        new(
            BulkProductReorderSettingsOutcome.Conflicted,
            0,
            BulkProductReorderSettingsRejection.None,
            conflicts);
}
