import { SwUpdate, UnrecoverableStateEvent, VersionEvent } from '@angular/service-worker';
import { Subject } from 'rxjs';
import { RELOAD_PAGE } from './app-update.service';

/** A stand-in for Angular's `SwUpdate` whose events a test raises by hand (issue #1388). */
export class FakeSwUpdate {
  readonly isEnabled: boolean;
  readonly versionUpdates = new Subject<VersionEvent>();
  readonly unrecoverable = new Subject<UnrecoverableStateEvent>();

  constructor(isEnabled = true) {
    this.isEnabled = isEnabled;
  }

  versionReady(): void {
    this.versionUpdates.next({
      type: 'VERSION_READY',
      currentVersion: { hash: 'old' },
      latestVersion: { hash: 'new' }
    });
  }

  broken(): void {
    this.unrecoverable.next({ type: 'UNRECOVERABLE_STATE', reason: 'test: a cached file is gone' });
  }
}

/** Providers for a fake worker and a spied reload. */
export function provideFakeUpdates(sw: FakeSwUpdate, reload: jest.Mock) {
  return [
    { provide: SwUpdate, useValue: sw },
    { provide: RELOAD_PAGE, useValue: reload }
  ];
}
