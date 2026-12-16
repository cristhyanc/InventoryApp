import { BulkReorderSettingsRow, reorderSettingsValidationError } from './bulk-reorder-settings';

/**
 * Copy for AI chat / Paste recommendations (issue #1408): a text round trip over the dialog's own
 * rows, so an operator can hand the current reorder settings to any chat or spreadsheet and bring a
 * reply back as proposed values. Nothing here calls an AI service, reaches sales or units-sold data,
 * or touches a file - it only builds and reads the same tab-separated table a person could type by
 * hand.
 */

export const AI_CHAT_COPY_INSTRUCTION =
  'Suggest an updated Low Stock Threshold and Restock To for each product below, then reply with ' +
  'the same four tab-separated columns, one row per product, keeping every Product ID unchanged.';

const COPY_HEADER = ['Product ID', 'Product name', 'Low Stock Threshold', 'Restock To'];
const HEADER_CELLS = COPY_HEADER.map((cell) => cell.trim().toLowerCase());

export const PASTE_MALFORMED_ROW_MESSAGE =
  'Could not read this row: expected four tab-separated values (Product ID, Product name, Low Stock Threshold, Restock To).';
export const PASTE_DUPLICATE_ID_MESSAGE = 'This Product ID appears more than once in the pasted text.';
export const PASTE_ID_NOT_IN_SELECTION_MESSAGE = 'This Product ID is not one of the selected products.';
export const PASTE_LOW_STOCK_THRESHOLD_NOT_A_NUMBER_MESSAGE = 'Low Stock Threshold must be a number.';
export const PASTE_RESTOCK_TO_NOT_A_NUMBER_MESSAGE = 'Restock To must be a number.';

/** A tab/line break inside a name would otherwise split or multiply a column, so each becomes a space. */
function sanitizeNameForCopy(name: string): string {
  return name.replace(/[\t\r\n]+/g, ' ');
}

/**
 * The instruction line, a blank line, the header and one tab-separated row per candidate - the
 * current Low Stock Threshold and current Restock To, the two fields this dialog already shows,
 * never a proposed value or anything from sales or units-sold data.
 */
export function aiChatCopyText(rows: readonly BulkReorderSettingsRow[]): string {
  const lines = rows.map((row) =>
    [row.productId, sanitizeNameForCopy(row.name), row.currentLowStockThreshold, row.currentRestockTo].join('\t')
  );

  return [AI_CHAT_COPY_INSTRUCTION, '', COPY_HEADER.join('\t'), ...lines].join('\n');
}

/** One pasted row, read against the dialog's own rows and never matched by name. */
export type ParsedPasteRow =
  | {
      readonly line: number;
      readonly kind: 'error';
      readonly message: string;
    }
  | {
      readonly line: number;
      readonly kind: 'ok';
      readonly productId: number;
      readonly pastedName: string;
      readonly matchedName: string;
      readonly nameMismatch: boolean;
      readonly lowStockThreshold: number;
      readonly restockTo: number;
    };

function isHeaderRow(cells: readonly string[]): boolean {
  return cells.length === HEADER_CELLS.length && cells.every((cell, index) => cell.trim().toLowerCase() === HEADER_CELLS[index]);
}

/** A whole number only - never a decimal, a sign other than `-`, or anything `Number` would coerce from blank/whitespace. */
function parseWholeNumber(raw: string): number | null {
  const trimmed = raw.trim();
  if (!/^-?\d+$/.test(trimmed)) {
    return null;
  }
  return Number(trimmed);
}

/**
 * A pasted value cell as the shared rule reads it: blank is `null` - checked before any numeric
 * parsing, so it is never read as `0` - and anything `Number` cannot read as a finite number is
 * `'not-a-number'`, a paste-only error a typed `<input type="number">` cannot produce.
 */
function parsePastedValue(raw: string): number | null | 'not-a-number' {
  const trimmed = raw.trim();
  if (trimmed === '') {
    return null;
  }
  const parsed = Number(trimmed);
  return Number.isFinite(parsed) ? parsed : 'not-a-number';
}

/**
 * Reads the clipboard's or the fallback box's text into one result per data row: with or without
 * the header, in any order, naming a subset of `rows`. Matching is by Product ID alone - a pasted
 * name is only ever compared for the mismatch warning, never used to find the row.
 */
export function parseAiChatPasteText(text: string, rows: readonly BulkReorderSettingsRow[]): ParsedPasteRow[] {
  const rowsById = new Map(rows.map((row) => [row.productId, row]));

  const dataLines = text
    .split(/\r\n|\r|\n/)
    .map((raw) => ({ raw, cells: raw.split('\t') }))
    .filter(({ raw }) => raw.trim() !== '')
    .filter(({ cells }, index) => !(index === 0 && isHeaderRow(cells)));

  const idCounts = new Map<number, number>();
  for (const { cells } of dataLines) {
    if (cells.length !== 4) {
      continue;
    }
    const productId = parseWholeNumber(cells[0]);
    if (productId === null) {
      continue;
    }
    idCounts.set(productId, (idCounts.get(productId) ?? 0) + 1);
  }

  return dataLines.map(({ cells }, index): ParsedPasteRow => {
    const line = index + 1;
    if (cells.length !== 4) {
      return { line, kind: 'error', message: PASTE_MALFORMED_ROW_MESSAGE };
    }

    const [idCell, nameCell, thresholdCell, restockToCell] = cells;
    const productId = parseWholeNumber(idCell);
    if (productId === null) {
      return { line, kind: 'error', message: PASTE_MALFORMED_ROW_MESSAGE };
    }

    const lowStockThreshold = parsePastedValue(thresholdCell);
    const restockTo = parsePastedValue(restockToCell);
    // A blank cell is reported by the shared rule below (as `null`), before either value is judged
    // as a number; a cell that is present but not a finite number is the paste's own error.
    if (lowStockThreshold !== null && restockTo !== null) {
      if (lowStockThreshold === 'not-a-number') {
        return { line, kind: 'error', message: PASTE_LOW_STOCK_THRESHOLD_NOT_A_NUMBER_MESSAGE };
      }
      if (restockTo === 'not-a-number') {
        return { line, kind: 'error', message: PASTE_RESTOCK_TO_NOT_A_NUMBER_MESSAGE };
      }
    }
    const threshold = lowStockThreshold === 'not-a-number' ? null : lowStockThreshold;
    const restock = restockTo === 'not-a-number' ? null : restockTo;

    // The same reorder-settings rule, and the same sentences, a typed row gets (bulk-reorder-settings.ts).
    const policyError = reorderSettingsValidationError(threshold, restock);
    if (policyError !== null) {
      return { line, kind: 'error', message: policyError };
    }

    if ((idCounts.get(productId) ?? 0) > 1) {
      return { line, kind: 'error', message: PASTE_DUPLICATE_ID_MESSAGE };
    }

    const matched = rowsById.get(productId);
    if (!matched) {
      return { line, kind: 'error', message: PASTE_ID_NOT_IN_SELECTION_MESSAGE };
    }

    const pastedName = nameCell.trim();
    return {
      line,
      kind: 'ok',
      productId,
      pastedName,
      matchedName: matched.name,
      nameMismatch: pastedName !== matched.name.trim(),
      // The shared rule accepted the pair, so neither value is blank.
      lowStockThreshold: threshold as number,
      restockTo: restock as number
    };
  });
}

/**
 * Writes every accepted parsed row's values into the matching row's proposed cells - the preview
 * `Apply changes` reads, never a save by itself - and leaves every other row exactly as it was.
 * `accepted` is `parseAiChatPasteText`'s own `'ok'` rows that either carry no name mismatch or whose
 * mismatch the operator has already ticked to accept.
 */
export function applyAiChatPasteRows(
  rows: readonly BulkReorderSettingsRow[],
  accepted: readonly Extract<ParsedPasteRow, { kind: 'ok' }>[]
): BulkReorderSettingsRow[] {
  const byId = new Map(accepted.map((row) => [row.productId, row]));
  return rows.map((row) => {
    const match = byId.get(row.productId);
    if (!match) {
      return row;
    }
    return {
      ...row,
      proposedLowStockThreshold: match.lowStockThreshold,
      proposedRestockTo: match.restockTo,
      serverMessage: null
    };
  });
}
