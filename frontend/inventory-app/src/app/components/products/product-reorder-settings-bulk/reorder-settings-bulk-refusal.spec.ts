import { HttpErrorResponse } from '@angular/common/http';
import {
  reorderSettingsBulkConflicts,
  reorderSettingsBulkErrorMessage,
  reorderSettingsBulkRefusedItems
} from './reorder-settings-bulk-refusal';

function problem(status: number, body: unknown): HttpErrorResponse {
  return new HttpErrorResponse({ status, error: body });
}

describe('reorderSettingsBulkErrorMessage', () => {
  it('reads the ProblemDetails message', () => {
    expect(reorderSettingsBulkErrorMessage(problem(409, { message: 'Changed since read.' }), 'fallback')).toBe(
      'Changed since read.'
    );
  });

  it('falls back to title, then detail, when message is absent', () => {
    expect(reorderSettingsBulkErrorMessage(problem(400, { title: 'Bad request' }), 'fallback')).toBe('Bad request');
    expect(reorderSettingsBulkErrorMessage(problem(400, { detail: 'Refused' }), 'fallback')).toBe('Refused');
  });

  it('falls back to the given message for a non-ProblemDetails failure', () => {
    expect(reorderSettingsBulkErrorMessage(new Error('network down'), 'fallback')).toBe('fallback');
    expect(reorderSettingsBulkErrorMessage(problem(500, {}), 'fallback')).toBe('fallback');
  });
});

describe('reorderSettingsBulkConflicts', () => {
  it('reads every conflict from a 409', () => {
    const conflicts = reorderSettingsBulkConflicts(
      problem(409, { conflicts: [{ productId: 7, lowStockThreshold: 3, restockTo: 12 }] })
    );

    expect(conflicts).toEqual([{ productId: 7, lowStockThreshold: 3, restockTo: 12 }]);
  });

  it('is null for a 400, for a malformed body, and for a non-HTTP failure', () => {
    expect(reorderSettingsBulkConflicts(problem(400, { conflicts: [{ productId: 1, lowStockThreshold: 1, restockTo: 1 }] }))).toBeNull();
    expect(reorderSettingsBulkConflicts(problem(409, { conflicts: 'not-an-array' }))).toBeNull();
    expect(reorderSettingsBulkConflicts(new Error('network down'))).toBeNull();
  });
});

describe('reorderSettingsBulkRefusedItems', () => {
  it('reads every refused item from a 400', () => {
    const refused = reorderSettingsBulkRefusedItems(
      problem(400, { refusedItems: [{ productId: 7, message: 'This product is retired.' }] })
    );

    expect(refused).toEqual([{ productId: 7, message: 'This product is retired.' }]);
  });

  it('is null for a 409, for a malformed body, and for a non-HTTP failure', () => {
    expect(reorderSettingsBulkRefusedItems(problem(409, { refusedItems: [{ productId: 1, message: 'x' }] }))).toBeNull();
    expect(reorderSettingsBulkRefusedItems(problem(400, { refusedItems: [{ productId: 'nope' }] }))).toEqual([]);
    expect(reorderSettingsBulkRefusedItems(new Error('network down'))).toBeNull();
  });
});
