import { EnvironmentProviders, isDevMode } from '@angular/core';
import { provideServiceWorker } from '@angular/service-worker';

/** The worker script the production build writes next to `index.html` (issue #1388). */
export const SERVICE_WORKER_SCRIPT = 'ngsw-worker.js';

/**
 * When the worker registers (issue #1388): once the app has been stable, or after 30 seconds at the
 * latest, so registering never competes with the first page load or the sign-in redirect.
 */
export const SERVICE_WORKER_REGISTRATION_STRATEGY = 'registerWhenStable:30000';

/**
 * Registers Restockroo's static-only service worker (issue #1388).
 *
 * It is enabled only outside dev mode. The development and `e2e` build configurations turn
 * optimization off, which keeps Angular in dev mode, and only the `production` configuration in
 * `angular.json` names `ngsw-config.json`, so those builds neither generate nor register a worker.
 * `SwUpdate` is still provided while disabled; its `isEnabled` is then `false` and it emits nothing.
 *
 * What the worker caches is decided by `ngsw-config.json` alone: the built static files only, never
 * an API or sign-in response and never `assets/config.json`.
 */
export function provideRestockrooServiceWorker(devMode: boolean = isDevMode()): EnvironmentProviders {
  return provideServiceWorker(SERVICE_WORKER_SCRIPT, {
    enabled: !devMode,
    registrationStrategy: SERVICE_WORKER_REGISTRATION_STRATEGY
  });
}
