using System.Text.Json.Serialization;
using Inventory.Domain.FinancialConfiguration;

namespace Inventory.Infrastructure.Models;

public class SiteCommissionAgreement : IBusinessOwned
{
    /// <summary>
    /// The owning business (issue #64). Stamped from the caller's resolved business on insert
    /// and immutable afterwards; never read from API input, and never serialised out.
    /// </summary>
    [JsonIgnore]
    public int BusinessId { get; set; }

    public int Id { get; set; }
    public long SiteId { get; set; }
    public DateTime EffectiveFrom { get; set; }
    public DateTime? EffectiveTo { get; set; }

    /// <summary>
    /// How the agreement charges commission (issue #1420). Every agreement stored before the type
    /// existed was migrated to <see cref="CommissionType.Percentage"/>, which is also the column's
    /// default.
    /// </summary>
    public CommissionType CommissionType { get; set; } = CommissionType.Percentage;

    /// <summary>The rate of a percentage agreement; <see langword="null"/> for a per-transaction one.</summary>
    public decimal? CommissionRate { get; set; }

    /// <summary>
    /// The amount owed for every completed sale a per-transaction agreement covers;
    /// <see langword="null"/> for a percentage one (issue #1420).
    /// </summary>
    public decimal? AmountPerTransaction { get; set; }

    /// <summary>
    /// The party this agreement is paid to (issue #1421), normalised by
    /// <see cref="SiteCommissionParty"/>: the empty string is the site itself, which is what every
    /// agreement stored before the column existed holds. A site may hold several agreements covering
    /// one date as long as each is paid to a different party.
    /// </summary>
    public string PaidTo { get; set; } = string.Empty;

    public CommissionFrequency Frequency { get; set; } = CommissionFrequency.None;

    /// <summary>The basis of a percentage agreement; <see langword="null"/> for a per-transaction one.</summary>
    public CommissionBasis? Basis { get; set; } = CommissionBasis.GrossSales;
    public int? PaymentDueDaysAfterPeriodEnd { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;

    /// <summary>
    /// The domain agreement this row stores (issue #1420 made it the one mapping, so every reader -
    /// the commission store, the machine dashboard and the site facts - carries the type and the
    /// amount per transaction alike).
    /// </summary>
    public CommissionAgreement ToDomain() =>
        new(
            Id,
            SiteId,
            EffectiveFrom,
            EffectiveTo,
            CommissionRate,
            Frequency,
            Basis,
            PaymentDueDaysAfterPeriodEnd,
            CreatedAt,
            UpdatedAt,
            CommissionType,
            AmountPerTransaction,
            SiteCommissionParty.Normalize(PaidTo));
}
