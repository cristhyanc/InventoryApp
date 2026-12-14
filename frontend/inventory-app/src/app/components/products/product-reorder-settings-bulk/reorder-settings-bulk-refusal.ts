import { HttpErrorResponse } from '@angular/common/http';

/**
 * Reads what `POST api/products/reorder-settings/bulk` (issue #1406) answers a refused or conflicted
 * batch with: the `ProblemDetails` shape `BulkProductReorderSettingsResponseMapper` writes, `message`
 * beside `title`/`detail` the way the bulk GST rule dialog's own refusal reader expects, with a
 * `409`'s `conflicts` and a `400`'s `refusedItems` read as the per-product lists they are.
 */

/** One product `conflicts` names on a `409`: the id, and the two reorder settings it carries now. */
export interface ReorderSettingsBulkConflict {
  readonly productId: number;
  readonly lowStockThreshold: number;
  readonly restockTo: number;
}

/** One product `refusedItems` names on a `400`: the id, and the rule's own sentence for it. */
export interface ReorderSettingsBulkRefusedItem {
  readonly productId: number;
  readonly message: string;
}

/** The sentence a refusal carries, falling back to a component-owned message for anything else. */
export function reorderSettingsBulkErrorMessage(error: unknown, fallback: string): string {
  if (error instanceof HttpErrorResponse) {
    const body = error.error as { message?: unknown; title?: unknown; detail?: unknown } | null;
    const message = body?.message ?? body?.title ?? body?.detail;
    if (typeof message === 'string' && message.trim().length > 0) {
      return message;
    }
  }

  return fallback;
}

/** `conflicts` from a `409`, or `null` when the failure is not that shape at all. */
export function reorderSettingsBulkConflicts(error: unknown): ReorderSettingsBulkConflict[] | null {
  if (!(error instanceof HttpErrorResponse) || error.status !== 409) {
    return null;
  }

  const body = error.error as { conflicts?: unknown } | null;
  if (!Array.isArray(body?.conflicts)) {
    return null;
  }

  return body.conflicts.filter(isConflict);
}

/** `refusedItems` from a `400`, or `null` when the failure is not that shape at all. */
export function reorderSettingsBulkRefusedItems(error: unknown): ReorderSettingsBulkRefusedItem[] | null {
  if (!(error instanceof HttpErrorResponse) || error.status !== 400) {
    return null;
  }

  const body = error.error as { refusedItems?: unknown } | null;
  if (!Array.isArray(body?.refusedItems)) {
    return null;
  }

  return body.refusedItems.filter(isRefusedItem);
}

function isConflict(value: unknown): value is ReorderSettingsBulkConflict {
  if (typeof value !== 'object' || value === null) {
    return false;
  }
  const candidate = value as { productId?: unknown; lowStockThreshold?: unknown; restockTo?: unknown };
  return (
    typeof candidate.productId === 'number' &&
    typeof candidate.lowStockThreshold === 'number' &&
    typeof candidate.restockTo === 'number'
  );
}

function isRefusedItem(value: unknown): value is ReorderSettingsBulkRefusedItem {
  if (typeof value !== 'object' || value === null) {
    return false;
  }
  const candidate = value as { productId?: unknown; message?: unknown };
  return typeof candidate.productId === 'number' && typeof candidate.message === 'string';
}
