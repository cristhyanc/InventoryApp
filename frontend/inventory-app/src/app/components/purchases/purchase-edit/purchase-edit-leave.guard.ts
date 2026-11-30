import { CanDeactivateFn } from '@angular/router';
import { PendingWorkGuarded } from '../../pick-list/pick-list-leave.guard';

/**
 * Edit purchase's `canDeactivate` guard (issue #1392): an in-app navigation away from a purchase
 * whose edits are not saved yet asks first. A reload or a closed tab is the browser's own
 * `beforeunload` prompt, which the page raises itself. Cancel and a successful save are the page's
 * own, already decided departures and ask nothing.
 */
export const confirmPurchaseEditLeave: CanDeactivateFn<PendingWorkGuarded> = (component) =>
  component?.confirmLeave() ?? true;
