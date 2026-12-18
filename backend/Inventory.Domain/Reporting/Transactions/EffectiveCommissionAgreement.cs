using Inventory.Domain.FinancialConfiguration;

namespace Inventory.Domain.Reporting.Transactions;

/// <summary>
/// The effective-dated terms of one site commission agreement, as the Transactions report reads them.
/// A percentage agreement carries a basis and a rate; a per-transaction agreement (issue #1420)
/// carries an amount per transaction and neither of those.
///
/// <para><paramref name="PaidTo"/> is the party it is paid to (issue #1421), normalised by
/// <see cref="SiteCommissionParty"/> - the empty string is the site itself - because a sale may be
/// covered by one agreement per party and the row's commission is the sum of them.</para>
/// </summary>
public readonly record struct EffectiveCommissionAgreement(
    long SiteId,
    DateTime EffectiveFrom,
    DateTime? EffectiveTo,
    CommissionBasis? Basis,
    decimal? CommissionRate,
    CommissionType CommissionType = CommissionType.Percentage,
    decimal? AmountPerTransaction = null,
    string PaidTo = "");
