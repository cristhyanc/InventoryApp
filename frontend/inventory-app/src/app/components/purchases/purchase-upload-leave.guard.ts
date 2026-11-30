import { CanDeactivateFn } from '@angular/router';
import { PendingWorkGuarded } from '../pick-list/pick-list-leave.guard';

/**
 * New purchase's `canDeactivate` guard (issue #1392): an in-app navigation away from a purchase
 * that is not saved yet asks first. A reload or a closed tab is the browser's own `beforeunload`
 * prompt, which the page raises itself. Cancel and a successful save are the page's own, already
 * decided departures and ask nothing.
 */
export const confirmPurchaseUploadLeave: CanDeactivateFn<PendingWorkGuarded> = (component) =>
  component?.confirmLeave() ?? true;
