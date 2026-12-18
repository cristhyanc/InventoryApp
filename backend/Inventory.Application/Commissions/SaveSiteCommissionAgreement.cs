using Inventory.Domain.Exceptions;
using Inventory.Domain.FinancialConfiguration;

namespace Inventory.Application.Commissions;

public sealed record SaveSiteCommissionAgreementInput(
    long SiteId,
    DateTime EffectiveFrom,
    DateTime? EffectiveTo,
    decimal? CommissionRate,
    CommissionFrequency Frequency,
    CommissionBasis? Basis,
    int? PaymentDueDaysAfterPeriodEnd,
    // Issue #1420: no type is read as Percentage, so an input built before the type existed adds
    // exactly the agreement it always added.
    CommissionType? CommissionType = null,
    decimal? AmountPerTransaction = null,
    // Issue #1421: the party the agreement is paid to. Nothing at all is the site itself, so an
    // input built before the party existed still adds the site's own agreement.
    string? PaidTo = null);

/// <summary>
/// Adds a site commission agreement, refusing one that overlaps an agreement the site already has
/// <strong>for the same party</strong>.
///
/// <para>Its commission terms - a percentage rate and basis, or a fixed amount per transaction - are
/// checked by <see cref="SiteCommissionAgreementTermsPolicy"/> first (issue #1420), and its
/// <c>Paid to</c> by <see cref="SiteCommissionParty"/> (issue #1421). A site may owe several parties
/// at once - $0.10 per transaction to JNV Vending and $0.20 to the site itself - so agreements of
/// one site may overlap as long as they are paid to different parties, compared trimmed and
/// case-insensitively with blank, whitespace and every spelling of "Site" as the one site party. Two
/// agreements for the same site and the same party still may not overlap.</para>
///
/// <para><strong>The overlap check and the insert are one operation</strong> (issue #1254). Both run
/// inside the store's <c>BEGIN IMMEDIATE</c> transaction, so the write lock is held before the check
/// reads the site's agreements: two callers adding overlapping agreements are serialised into a
/// refusal rather than both passing a check and both inserting, and an agreement being ended
/// (<see cref="EndSiteCommissionAgreement"/>) cannot commit between this check and this insert.
/// Ending the 10% agreement on 30 June and adding 12% from 1 July therefore either sees the ended
/// agreement or waits for it - never the state in between.</para>
/// </summary>
public sealed class SaveSiteCommissionAgreement
{
    private readonly ISiteCommissionStore _store;

    public SaveSiteCommissionAgreement(ISiteCommissionStore store)
    {
        _store = store;
    }

    public async Task<CommissionAgreement> Handle(
        SaveSiteCommissionAgreementInput input,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);

        // The terms and the party are decided before the transaction opens: a refusal here reads and
        // writes nothing (issues #1420 and #1421).
        var terms = SiteCommissionAgreementTermsPolicy.Decide(
            input.CommissionType, input.CommissionRate, input.Basis, input.AmountPerTransaction);
        if (SiteCommissionParty.Refusal(input.PaidTo) is { } refusal)
            throw new DomainValidationException(refusal);
        var paidTo = SiteCommissionParty.Normalize(input.PaidTo);

        var effectiveFrom = input.EffectiveFrom.Date;
        var effectiveTo = input.EffectiveTo?.Date;

        await using var transaction = await _store
            .BeginWriteTransactionAsync(cancellationToken)
            .ConfigureAwait(false);

        if (await _store.HasOverlappingAgreementAsync(
                input.SiteId, paidTo, effectiveFrom, effectiveTo, cancellationToken).ConfigureAwait(false))
            throw new DomainConflictException(
                $"The agreement overlaps an existing agreement for this site paid to {SiteCommissionParty.DisplayName(paidTo)}.");

        var added = await _store.AddAgreementAsync(
            new CommissionAgreement(
                0,
                input.SiteId,
                effectiveFrom,
                effectiveTo,
                terms.CommissionRate,
                input.Frequency,
                terms.Basis,
                input.PaymentDueDaysAfterPeriodEnd,
                default,
                default,
                terms.CommissionType,
                terms.AmountPerTransaction,
                paidTo),
            cancellationToken).ConfigureAwait(false);

        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);

        return added;
    }
}
