import { CanDeactivateFn } from '@angular/router';
import { PendingWorkGuarded } from '../pick-list/pick-list-leave.guard';

/**
 * Machine Details' `canDeactivate` guard (issue #1392): an in-app navigation away from the page
 * while its Sync Restock section holds an unapplied decision asks first. A reload or a closed tab
 * is the browser's own `beforeunload` prompt, which the page raises itself. Sync Restock is a
 * section of the page rather than a route of its own, so the page asks it directly rather than
 * through a guard of its own.
 */
export const confirmMachineDetailLeave: CanDeactivateFn<PendingWorkGuarded> = (component) =>
  component?.confirmLeave() ?? true;
