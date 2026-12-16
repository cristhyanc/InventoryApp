import { ProductReorderSettingsBulkItem } from '../../../models/models';

/**
 * Bulk edit reorder settings (issue #1407): the pure row model and rules behind
 * `ProductReorderSettingsBulkComponent`, kept out of the Angular class so the validation, the common
 * value fill-in and the request it builds are each one small, directly testable function.
 */

/** What the page selected: a product's id, name and the two reorder settings it carries right now. */
export interface BulkReorderSettingsCandidate {
  readonly productId: number;
  readonly name: string;
  readonly lowStockThreshold: number;
  readonly restockTo: number;
}

/**
 * One row of the dialog's working draft. `currentLowStockThreshold`/`currentRestockTo` are the
 * concurrency token `POST reorder-settings/bulk` checks `expectedLowStockThreshold`/
 * `expectedRestockTo` against; they start at the candidate's own values and are only ever replaced by
 * the server's own answer to a `409`, never guessed at on this side.
 *
 * `proposedLowStockThreshold`/`proposedRestockTo` start equal to the current values - editing either
 * one is what makes a row eligible to change - and are `null` exactly while the operator has left the
 * cell blank, which {@link rowValidationError} reports as its own error rather than as `0`.
 */
export interface BulkReorderSettingsRow {
  readonly productId: number;
  readonly name: string;
  currentLowStockThreshold: number;
  currentRestockTo: number;
  included: boolean;
  proposedLowStockThreshold: number | null;
  proposedRestockTo: number | null;
  /** The server's own sentence about this row (a `409` conflict or a `400` refusal), or `null`. */
  serverMessage: string | null;
}

export const VALUES_REQUIRED_MESSAGE = 'Low Stock Threshold and Restock To are required.';
export const NEGATIVE_LOW_STOCK_THRESHOLD_MESSAGE = 'Low Stock Threshold cannot be negative.';
export const NEGATIVE_RESTOCK_TO_MESSAGE = 'Restock To cannot be negative.';
export const RESTOCK_TO_BELOW_THRESHOLD_MESSAGE =
  'Restock To must be greater than or equal to the Low Stock Threshold.';

/** One row per candidate, starting selected and with every proposed value equal to its current one. */
export function initialBulkReorderSettingsRows(
  candidates: readonly BulkReorderSettingsCandidate[]
): BulkReorderSettingsRow[] {
  return candidates.map((candidate) => ({
    productId: candidate.productId,
    name: candidate.name,
    currentLowStockThreshold: candidate.lowStockThreshold,
    currentRestockTo: candidate.restockTo,
    included: true,
    proposedLowStockThreshold: candidate.lowStockThreshold,
    proposedRestockTo: candidate.restockTo,
    serverMessage: null
  }));
}

/**
 * `Inventory.Domain.Products.ProductRestockPolicy.Validate`, mirrored for as-you-type validation -
 * the same rule and the same sentences `ProductFormComponent` (Edit Product) checks. A blank cell is
 * this rule's own error (`VALUES_REQUIRED_MESSAGE`), never read as `0`.
 */
export function rowValidationError(row: BulkReorderSettingsRow): string | null {
  return reorderSettingsValidationError(row.proposedLowStockThreshold, row.proposedRestockTo);
}

/**
 * The one reorder-settings rule behind {@link rowValidationError}, for a pair of values wherever it
 * came from - typed into a row or pasted from an AI chat reply (`reorder-settings-ai-chat.ts`, issue
 * #1408) - so a pasted pair is accepted or refused with exactly the sentence a typed one would get.
 * `null` is a blank value, this rule's own error, never `0`.
 */
export function reorderSettingsValidationError(
  lowStockThreshold: number | null,
  restockTo: number | null
): string | null {
  if (lowStockThreshold === null || restockTo === null) {
    return VALUES_REQUIRED_MESSAGE;
  }
  if (lowStockThreshold < 0) {
    return NEGATIVE_LOW_STOCK_THRESHOLD_MESSAGE;
  }
  if (restockTo < 0) {
    return NEGATIVE_RESTOCK_TO_MESSAGE;
  }
  if (restockTo < lowStockThreshold) {
    return RESTOCK_TO_BELOW_THRESHOLD_MESSAGE;
  }
  return null;
}

/** Whether the proposed pair differs from what this row carries now (ignored while either is blank). */
export function rowIsChanged(row: BulkReorderSettingsRow): boolean {
  return (
    row.proposedLowStockThreshold !== row.currentLowStockThreshold ||
    row.proposedRestockTo !== row.currentRestockTo
  );
}

/** Whether `Apply changes` would actually submit this row: included, valid, and genuinely different. */
export function rowWillSubmit(row: BulkReorderSettingsRow): boolean {
  return row.included && rowIsChanged(row) && rowValidationError(row) === null;
}

/** "N products will change" - exactly the rows the next `Apply changes` would submit. */
export function changingRowCount(rows: readonly BulkReorderSettingsRow[]): number {
  return rows.filter(rowWillSubmit).length;
}

/**
 * `Apply to selected rows`: writes a common value into every included row's proposed cell, leaving a
 * row's own value alone wherever the common field was left blank (`null`) - the rule the issue states
 * in so many words. A row that is not included is never touched, so clearing a common field after
 * deselecting a row cannot undo an edit the operator made deliberately.
 */
export function applyCommonValues(
  rows: readonly BulkReorderSettingsRow[],
  commonLowStockThreshold: number | null,
  commonRestockTo: number | null
): BulkReorderSettingsRow[] {
  return rows.map((row) => {
    if (!row.included) {
      return row;
    }
    return {
      ...row,
      // `??` falls back only for a blank (`null`) common field: a common `0` is a value the operator
      // typed and is written to the row like any other.
      proposedLowStockThreshold: commonLowStockThreshold ?? row.proposedLowStockThreshold,
      proposedRestockTo: commonRestockTo ?? row.proposedRestockTo,
      serverMessage: null
    };
  });
}

/**
 * The batch `POST api/products/reorder-settings/bulk` sends: exactly the rows {@link rowWillSubmit}
 * accepts, each with the expected values it was read as (`current...`) beside the proposed ones - "the
 * values the operator saw" the issue requires, never a value re-read at submit time.
 */
export function reorderSettingsBulkRequestItems(
  rows: readonly BulkReorderSettingsRow[]
): ProductReorderSettingsBulkItem[] {
  return rows.filter(rowWillSubmit).map((row) => ({
    productId: row.productId,
    expectedLowStockThreshold: row.currentLowStockThreshold,
    expectedRestockTo: row.currentRestockTo,
    // rowWillSubmit guarantees neither proposed value is null.
    lowStockThreshold: row.proposedLowStockThreshold as number,
    restockTo: row.proposedRestockTo as number
  }));
}
