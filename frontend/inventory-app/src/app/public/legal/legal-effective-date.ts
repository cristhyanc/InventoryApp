/**
 * The effective date both legal pages show (issue #1214). The owner's draft asks that, when both
 * pages go live together, they share the publication date; the owner set it to 13 November 2026.
 *
 * Issue #1429 republished the Privacy Policy with the machine customer feedback disclosure and
 * moved this shared date to 16 December 2026 - the Terms of Use text itself did not change, but
 * the one agreement ("I agree to the Terms of Use and the Privacy Policy") the two pages back is a
 * single version, moved as one (`Inventory.Domain.Legal.LegalTerms.CurrentVersion`).
 */
export const LEGAL_EFFECTIVE_DATE = '16 December 2026';
