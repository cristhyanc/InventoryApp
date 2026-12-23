/**
 * How a site commission agreement's terms read on screen (issue #1422). The server stays the
 * authority for every amount: these helpers only turn the type, rate, basis and amount the API
 * returns into a label, and never calculate commission.
 *
 * The agreement API publishes the commission type and basis as numbers (no string enum converter is
 * configured), while the Transactions report publishes its type as a name; both are accepted here.
 */

/** `CommissionType.Percentage` and `CommissionType.PerTransaction` (issue #1420). */
export const COMMISSION_TYPE_PERCENTAGE = 0;
export const COMMISSION_TYPE_PER_TRANSACTION = 1;

/** The name a blank Paid to is shown as: the site itself (issue #1421). */
export const SITE_PARTY_NAME = 'Site';

/** The longest Paid to the API accepts, measured after trimming (issue #1421, #1286). */
export const PAID_TO_MAX_LENGTH = 100;

/** The highest amount per transaction the API accepts (issue #1420). */
export const MAX_AMOUNT_PER_TRANSACTION = 10;

/** The API's own refusal sentences (`SiteCommissionAgreementTermsPolicy`, `FieldLengthLimit`). */
export const AMOUNT_OUT_OF_RANGE_MESSAGE = 'The amount per transaction must be more than $0.00 and no more than $10.00.';
export const AMOUNT_PRECISION_MESSAGE = 'The amount per transaction can have at most two decimal places.';
export const PAID_TO_TOO_LONG_MESSAGE = `Paid to must be ${PAID_TO_MAX_LENGTH} characters or fewer.`;

export interface CommissionTerms {
  commissionType?: number | string | null;
  commissionRate?: number | null;
  amountPerTransaction?: number | null;
}

/** Whether the terms are a fixed amount per transaction, whichever way the type was published. */
export function isPerTransaction(terms: CommissionTerms): boolean {
  return terms.commissionType === COMMISSION_TYPE_PER_TRANSACTION || terms.commissionType === 'PerTransaction';
}

/**
 * "Site" for a blank Paid to or any spelling of "Site" - which the API stores as the site itself -
 * otherwise the party's own name, trimmed.
 */
export function paidToLabel(paidTo: string | null | undefined): string {
  const trimmed = (paidTo ?? '').trim();
  return trimmed.length === 0 || trimmed.toUpperCase() === SITE_PARTY_NAME.toUpperCase() ? SITE_PARTY_NAME : trimmed;
}

/** Whether two Paid to values name one party, compared the way the API compares them. */
export function isSameParty(first: string | null | undefined, second: string | null | undefined): boolean {
  return paidToLabel(first).toUpperCase() === paidToLabel(second).toUpperCase();
}

export function commissionTypeLabel(terms: CommissionTerms): string {
  return isPerTransaction(terms) ? 'Fixed amount per transaction' : 'Percentage of sales';
}

/**
 * "$0.20 per transaction" or "10%" (or "10.00%" with `minimumRateDigits` 2), or `null` when the
 * terms carry neither - which the report uses for a party whose terms changed during the period.
 */
export function commissionTermsLabel(terms: CommissionTerms, minimumRateDigits = 0): string | null {
  if (isPerTransaction(terms)) {
    return terms.amountPerTransaction == null ? null : `${money(terms.amountPerTransaction)} per transaction`;
  }
  if (terms.commissionRate == null) {
    return null;
  }
  const percent = new Intl.NumberFormat('en-AU', {
    minimumFractionDigits: minimumRateDigits,
    maximumFractionDigits: 2
  }).format(terms.commissionRate * 100);
  return `${percent}%`;
}

export function basisLabel(basis: number | null | undefined): string {
  if (basis == null) return '—';
  return ['Gross Sales', 'Card Sales', 'Sales ex GST'][basis] ?? 'Unknown';
}

/**
 * The first rule a per-transaction amount breaks, as the API words it, or `null` when it is
 * accepted: more than $0.00, at most $10.00, at most two decimal places.
 */
export function amountPerTransactionRefusal(amount: number | null | undefined): string | null {
  if (amount == null || Number.isNaN(amount) || amount <= 0 || amount > MAX_AMOUNT_PER_TRANSACTION) {
    return AMOUNT_OUT_OF_RANGE_MESSAGE;
  }
  // Compared in whole cents with a tolerance, so 0.1 + 0.2 style binary noise is not a third decimal.
  const cents = amount * 100;
  return Math.abs(cents - Math.round(cents)) > 1e-6 ? AMOUNT_PRECISION_MESSAGE : null;
}

/** The API's refusal for a Paid to longer than the limit, measured after trimming. */
export function paidToRefusal(paidTo: string | null | undefined): string | null {
  return (paidTo ?? '').trim().length > PAID_TO_MAX_LENGTH ? PAID_TO_TOO_LONG_MESSAGE : null;
}

function money(value: number): string {
  return new Intl.NumberFormat('en-AU', { style: 'currency', currency: 'AUD' }).format(value);
}
