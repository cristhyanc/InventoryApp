import {
  BulkReorderSettingsCandidate,
  BulkReorderSettingsRow,
  NEGATIVE_LOW_STOCK_THRESHOLD_MESSAGE,
  NEGATIVE_RESTOCK_TO_MESSAGE,
  RESTOCK_TO_BELOW_THRESHOLD_MESSAGE,
  VALUES_REQUIRED_MESSAGE,
  applyCommonValues,
  changingRowCount,
  initialBulkReorderSettingsRows,
  reorderSettingsBulkRequestItems,
  rowValidationError,
  rowWillSubmit
} from './bulk-reorder-settings';

function candidate(overrides: Partial<BulkReorderSettingsCandidate> = {}): BulkReorderSettingsCandidate {
  return { productId: 1, name: 'Widget', lowStockThreshold: 5, restockTo: 20, ...overrides };
}

function row(overrides: Partial<BulkReorderSettingsRow> = {}): BulkReorderSettingsRow {
  return {
    productId: 1,
    name: 'Widget',
    currentLowStockThreshold: 5,
    currentRestockTo: 20,
    included: true,
    proposedLowStockThreshold: 5,
    proposedRestockTo: 20,
    serverMessage: null,
    ...overrides
  };
}

describe('initialBulkReorderSettingsRows', () => {
  it('starts every row included with the proposed values equal to the current ones', () => {
    const rows = initialBulkReorderSettingsRows([candidate({ productId: 7, name: 'Cola', lowStockThreshold: 3, restockTo: 12 })]);

    expect(rows).toEqual([
      {
        productId: 7,
        name: 'Cola',
        currentLowStockThreshold: 3,
        currentRestockTo: 12,
        included: true,
        proposedLowStockThreshold: 3,
        proposedRestockTo: 12,
        serverMessage: null
      }
    ]);
  });
});

describe('rowValidationError (Edit Product\'s own rule)', () => {
  it('is an error - never a silent zero - when either cell is blank', () => {
    expect(rowValidationError(row({ proposedLowStockThreshold: null }))).toBe(VALUES_REQUIRED_MESSAGE);
    expect(rowValidationError(row({ proposedRestockTo: null }))).toBe(VALUES_REQUIRED_MESSAGE);
  });

  it('refuses a negative Low Stock Threshold', () => {
    expect(rowValidationError(row({ proposedLowStockThreshold: -1 }))).toBe(NEGATIVE_LOW_STOCK_THRESHOLD_MESSAGE);
  });

  it('refuses a negative Restock To', () => {
    expect(rowValidationError(row({ proposedRestockTo: -1 }))).toBe(NEGATIVE_RESTOCK_TO_MESSAGE);
  });

  it('refuses a Restock To below the Low Stock Threshold', () => {
    expect(rowValidationError(row({ proposedLowStockThreshold: 10, proposedRestockTo: 9 }))).toBe(
      RESTOCK_TO_BELOW_THRESHOLD_MESSAGE
    );
  });

  it('accepts a valid pair, Restock To equal to the threshold included', () => {
    expect(rowValidationError(row({ proposedLowStockThreshold: 10, proposedRestockTo: 10 }))).toBeNull();
  });
});

describe('rowWillSubmit', () => {
  it('is false for an unchanged row even when included and valid', () => {
    expect(rowWillSubmit(row())).toBe(false);
  });

  it('is false for a changed row that is not included', () => {
    expect(rowWillSubmit(row({ included: false, proposedLowStockThreshold: 9 }))).toBe(false);
  });

  it('is false for a changed, included row that is invalid', () => {
    expect(rowWillSubmit(row({ proposedLowStockThreshold: 9, proposedRestockTo: null }))).toBe(false);
  });

  it('is true for a changed, included, valid row', () => {
    expect(rowWillSubmit(row({ proposedLowStockThreshold: 9 }))).toBe(true);
  });
});

describe('changingRowCount', () => {
  it('counts only the rows the next Apply changes would actually submit', () => {
    const rows = [
      row({ productId: 1, proposedLowStockThreshold: 9 }), // changed, included, valid
      row({ productId: 2 }), // unchanged
      row({ productId: 3, included: false, proposedLowStockThreshold: 9 }), // changed but excluded
      row({ productId: 4, proposedLowStockThreshold: 9, proposedRestockTo: null }) // changed but invalid
    ];

    expect(changingRowCount(rows)).toBe(1);
  });
});

describe('applyCommonValues', () => {
  it('fills a common value into every included row, leaving a blank common field untouched', () => {
    const rows = [
      row({ productId: 1, proposedLowStockThreshold: 1, proposedRestockTo: 1 }),
      row({ productId: 2, proposedLowStockThreshold: 2, proposedRestockTo: 2 })
    ];

    const result = applyCommonValues(rows, 10, null);

    expect(result.map((r) => r.proposedLowStockThreshold)).toEqual([10, 10]);
    expect(result.map((r) => r.proposedRestockTo)).toEqual([1, 2]);
  });

  it('writes a common zero, which is a typed value and not a blank field', () => {
    const rows = [row({ productId: 1, proposedLowStockThreshold: 5, proposedRestockTo: 20 })];

    const result = applyCommonValues(rows, 0, 0);

    expect(result[0].proposedLowStockThreshold).toBe(0);
    expect(result[0].proposedRestockTo).toBe(0);
  });

  it('never touches a row the operator deselected', () => {
    const rows = [row({ productId: 1, included: false, proposedLowStockThreshold: 1 })];

    const result = applyCommonValues(rows, 99, 99);

    expect(result[0].proposedLowStockThreshold).toBe(1);
  });

  it('clears a previous server message once a common value is reapplied to the row', () => {
    const rows = [row({ productId: 1, serverMessage: 'Changed since read.' })];

    const result = applyCommonValues(rows, 5, 5);

    expect(result[0].serverMessage).toBeNull();
  });
});

describe('reorderSettingsBulkRequestItems', () => {
  it('sends only the changed, included, valid rows, with the expected values the operator saw', () => {
    const rows = [
      row({ productId: 1, currentLowStockThreshold: 5, currentRestockTo: 20, proposedLowStockThreshold: 8, proposedRestockTo: 25 }),
      row({ productId: 2 }), // unchanged, excluded from the request
      row({ productId: 3, included: false, proposedLowStockThreshold: 8 }) // excluded by the operator
    ];

    expect(reorderSettingsBulkRequestItems(rows)).toEqual([
      {
        productId: 1,
        expectedLowStockThreshold: 5,
        expectedRestockTo: 20,
        lowStockThreshold: 8,
        restockTo: 25
      }
    ]);
  });
});
