import { CanDeactivateFn } from '@angular/router';
import { PendingWorkGuarded } from '../pick-list/pick-list-leave.guard';

/**
 * Stock History's `canDeactivate` guard (issue #1392): an in-app navigation away from the page
 * while its Adjust stock panel holds a Machine refill in progress asks first. A reload or a closed
 * tab is the browser's own `beforeunload` prompt, which the page raises itself. The panel is a
 * drawer, not a route of its own, so the page asks it directly rather than through a guard of its
 * own.
 */
export const confirmStockHistoryLeave: CanDeactivateFn<PendingWorkGuarded> = (component) =>
  component?.confirmLeave() ?? true;
