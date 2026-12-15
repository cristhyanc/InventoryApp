import { BulkReorderSettingsRow } from './bulk-reorder-settings';
import {
  AI_CHAT_COPY_INSTRUCTION,
  PASTE_BLANK_VALUE_MESSAGE,
  PASTE_DUPLICATE_ID_MESSAGE,
  PASTE_ID_NOT_IN_SELECTION_MESSAGE,
  PASTE_MALFORMED_ROW_MESSAGE,
  PASTE_RESTOCK_BELOW_THRESHOLD_MESSAGE,
  ParsedPasteRow,
  aiChatCopyText,
  applyAiChatPasteRows,
  parseAiChatPasteText
} from './reorder-settings-ai-chat';

function row(overrides: Partial<BulkReorderSettingsRow> = {}): BulkReorderSettingsRow {
  return {
    productId: 1,
    name: 'Cola',
    currentLowStockThreshold: 5,
    currentRestockTo: 20,
    included: true,
    proposedLowStockThreshold: 5,
    proposedRestockTo: 20,
    serverMessage: null,
    ...overrides
  };
}

describe('aiChatCopyText', () => {
  it('starts with the instruction line, a blank line, then the header and one tab-separated row per candidate', () => {
    const text = aiChatCopyText([
      row({ productId: 1, name: 'Cola', currentLowStockThreshold: 5, currentRestockTo: 20 }),
      row({ productId: 2, name: 'Chips', currentLowStockThreshold: 3, currentRestockTo: 12 })
    ]);

    expect(text.split('\n')).toEqual([
      AI_CHAT_COPY_INSTRUCTION,
      '',
      'Product ID\tProduct name\tLow Stock Threshold\tRestock To',
      '1\tCola\t5\t20',
      '2\tChips\t3\t12'
    ]);
  });

  it('copies the current values, never the proposed ones', () => {
    const text = aiChatCopyText([
      row({ productId: 1, name: 'Cola', currentLowStockThreshold: 5, currentRestockTo: 20, proposedLowStockThreshold: 9, proposedRestockTo: 30 })
    ]);

    expect(text).toContain('1\tCola\t5\t20');
    expect(text).not.toContain('9');
    expect(text).not.toContain('30');
  });

  it('replaces a tab or line break inside a name with a space, so it cannot split or multiply a column', () => {
    const text = aiChatCopyText([row({ productId: 1, name: 'Cola\tLime\nBottle' })]);

    expect(text).toContain('1\tCola Lime Bottle\t5\t20');
  });
});

describe('parseAiChatPasteText', () => {
  const rows = [
    row({ productId: 1, name: 'Cola', currentLowStockThreshold: 5, currentRestockTo: 20 }),
    row({ productId: 2, name: 'Chips', currentLowStockThreshold: 3, currentRestockTo: 12 })
  ];

  it('accepts a header and the rows in the order they were selected', () => {
    const text = ['Product ID\tProduct name\tLow Stock Threshold\tRestock To', '1\tCola\t8\t25', '2\tChips\t4\t15'].join('\n');

    const result = parseAiChatPasteText(text, rows);

    expect(result).toEqual([
      { line: 1, kind: 'ok', productId: 1, pastedName: 'Cola', matchedName: 'Cola', nameMismatch: false, lowStockThreshold: 8, restockTo: 25 },
      { line: 2, kind: 'ok', productId: 2, pastedName: 'Chips', matchedName: 'Chips', nameMismatch: false, lowStockThreshold: 4, restockTo: 15 }
    ]);
  });

  it('accepts the same text with no header at all', () => {
    const text = ['1\tCola\t8\t25', '2\tChips\t4\t15'].join('\n');

    const result = parseAiChatPasteText(text, rows);

    expect(result.every((r) => r.kind === 'ok')).toBe(true);
    expect(result).toHaveLength(2);
  });

  it('accepts the rows in reordered order, matched by Product ID rather than position', () => {
    const text = ['2\tChips\t4\t15', '1\tCola\t8\t25'].join('\n');

    const result = parseAiChatPasteText(text, rows) as Extract<ParsedPasteRow, { kind: 'ok' }>[];

    expect(result.map((r) => r.productId)).toEqual([2, 1]);
  });

  it('accepts a subset of the selected products, leaving the rest alone', () => {
    const text = '2\tChips\t4\t15';

    const result = parseAiChatPasteText(text, rows);

    expect(result).toEqual([
      { line: 1, kind: 'ok', productId: 2, pastedName: 'Chips', matchedName: 'Chips', nameMismatch: false, lowStockThreshold: 4, restockTo: 15 }
    ]);
  });

  it('matches by Product ID alone, never by name, even when the pasted name matches nothing', () => {
    const text = '1\tSomething else entirely\t8\t25';

    const result = parseAiChatPasteText(text, rows) as Extract<ParsedPasteRow, { kind: 'ok' }>[];

    expect(result[0].kind).toBe('ok');
    expect(result[0].productId).toBe(1);
    expect(result[0].nameMismatch).toBe(true);
  });

  it('warns, rather than errors, when a pasted name differs from the matched product name', () => {
    const text = '1\tCherry Cola\t8\t25';

    const result = parseAiChatPasteText(text, rows) as Extract<ParsedPasteRow, { kind: 'ok' }>[];

    expect(result[0].kind).toBe('ok');
    expect(result[0].nameMismatch).toBe(true);
    expect(result[0].matchedName).toBe('Cola');
  });

  it('reports a malformed row that does not have four tab-separated columns', () => {
    const result = parseAiChatPasteText('1\tCola\t8', rows);

    expect(result).toEqual([{ line: 1, kind: 'error', message: PASTE_MALFORMED_ROW_MESSAGE }]);
  });

  it('reports a malformed row when the Product ID is not a whole number', () => {
    const result = parseAiChatPasteText('abc\tCola\t8\t25', rows);

    expect(result).toEqual([{ line: 1, kind: 'error', message: PASTE_MALFORMED_ROW_MESSAGE }]);
  });

  it('reports a non-numeric value', () => {
    const result = parseAiChatPasteText('1\tCola\tabc\t25', rows);

    expect(result[0]).toEqual({ line: 1, kind: 'error', message: 'Low Stock Threshold must be a number that is zero or greater.' });
  });

  it('reports a negative value', () => {
    const result = parseAiChatPasteText('1\tCola\t8\t-1', rows);

    expect(result[0]).toEqual({ line: 1, kind: 'error', message: 'Restock To must be a number that is zero or greater.' });
  });

  it('reports Restock To below the Low Stock Threshold', () => {
    const result = parseAiChatPasteText('1\tCola\t20\t5', rows);

    expect(result).toEqual([{ line: 1, kind: 'error', message: PASTE_RESTOCK_BELOW_THRESHOLD_MESSAGE }]);
  });

  it('reports a blank value as its own error, never reading it as zero', () => {
    const blankThreshold = parseAiChatPasteText('1\tCola\t\t25', rows);
    const blankRestockTo = parseAiChatPasteText('1\tCola\t8\t', rows);

    expect(blankThreshold).toEqual([{ line: 1, kind: 'error', message: PASTE_BLANK_VALUE_MESSAGE }]);
    expect(blankRestockTo).toEqual([{ line: 1, kind: 'error', message: PASTE_BLANK_VALUE_MESSAGE }]);
  });

  it('reports a duplicate Product ID on every row that repeats it', () => {
    const text = ['1\tCola\t8\t25', '1\tCola\t9\t30'].join('\n');

    const result = parseAiChatPasteText(text, rows);

    expect(result).toEqual([
      { line: 1, kind: 'error', message: PASTE_DUPLICATE_ID_MESSAGE },
      { line: 2, kind: 'error', message: PASTE_DUPLICATE_ID_MESSAGE }
    ]);
  });

  it('reports a Product ID that is not one of the selected products', () => {
    const result = parseAiChatPasteText('99\tMystery\t8\t25', rows);

    expect(result).toEqual([{ line: 1, kind: 'error', message: PASTE_ID_NOT_IN_SELECTION_MESSAGE }]);
  });

  it('ignores blank lines between rows', () => {
    const text = ['1\tCola\t8\t25', '', '2\tChips\t4\t15', ''].join('\n');

    const result = parseAiChatPasteText(text, rows);

    expect(result).toHaveLength(2);
  });
});

describe('applyAiChatPasteRows', () => {
  const rows = [
    row({ productId: 1, name: 'Cola', proposedLowStockThreshold: 5, proposedRestockTo: 20 }),
    row({ productId: 2, name: 'Chips', proposedLowStockThreshold: 3, proposedRestockTo: 12 })
  ];

  function ok(overrides: Partial<Extract<ParsedPasteRow, { kind: 'ok' }>> = {}): Extract<ParsedPasteRow, { kind: 'ok' }> {
    return {
      line: 1,
      kind: 'ok',
      productId: 1,
      pastedName: 'Cola',
      matchedName: 'Cola',
      nameMismatch: false,
      lowStockThreshold: 9,
      restockTo: 30,
      ...overrides
    };
  }

  it('fills the proposed values of exactly the accepted rows, leaving every other row untouched', () => {
    const result = applyAiChatPasteRows(rows, [ok({ productId: 1, lowStockThreshold: 9, restockTo: 30 })]);

    expect(result[0].proposedLowStockThreshold).toBe(9);
    expect(result[0].proposedRestockTo).toBe(30);
    expect(result[1]).toBe(rows[1]);
  });

  it('clears a previous server message on a row the paste updates', () => {
    const withMessage = [row({ productId: 1, serverMessage: 'Changed since read.' })];

    const result = applyAiChatPasteRows(withMessage, [ok({ productId: 1 })]);

    expect(result[0].serverMessage).toBeNull();
  });
});
