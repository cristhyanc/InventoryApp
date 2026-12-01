import { DOCUMENT } from '@angular/common';
import { DestroyRef, Injectable, inject } from '@angular/core';
import { BehaviorSubject, Observable, distinctUntilChanged } from 'rxjs';

/**
 * What the browser reports about this device's network connection (issue #1391, decision D5 of
 * parent #1385), shared by everything that wants to show it.
 *
 * It is **advisory only**. The initial value is `navigator.onLine` and every change after that is
 * the window's own `online`/`offline` event; nothing here polls the backend, retries a request,
 * queues a write or caches a response. `true` means only that the device has *some* network - not
 * that the API is reachable - so a request that fails while this says online keeps whatever
 * error handling it already had, and nothing ever describes a write as successful because the
 * connection came back.
 *
 * It is root-provided, so there is exactly one pair of window listeners however many components
 * read it or however often the router rebuilds a page; the listeners are removed when the root
 * injector is destroyed (an application teardown, or the end of a test).
 *
 * A browser that exposes no `navigator.onLine` (a non-browser platform) is treated as online,
 * because an indicator that cannot tell must never claim the device is offline.
 */
@Injectable({ providedIn: 'root' })
export class ConnectionStatusService {
  private readonly onlineSubject: BehaviorSubject<boolean>;

  /** `true` while the browser reports a network connection; emits only on an actual change. */
  readonly online$: Observable<boolean>;

  constructor() {
    const view = inject(DOCUMENT).defaultView;
    this.onlineSubject = new BehaviorSubject<boolean>(readOnLine(view));
    this.online$ = this.onlineSubject.pipe(distinctUntilChanged());

    if (view === null) {
      return;
    }

    const goOnline = (): void => this.onlineSubject.next(true);
    const goOffline = (): void => this.onlineSubject.next(false);
    view.addEventListener('online', goOnline);
    view.addEventListener('offline', goOffline);

    inject(DestroyRef).onDestroy(() => {
      view.removeEventListener('online', goOnline);
      view.removeEventListener('offline', goOffline);
      this.onlineSubject.complete();
    });
  }

  /** The current answer, for a caller that needs it once rather than as it changes. */
  get isOnline(): boolean {
    return this.onlineSubject.value;
  }
}

function readOnLine(view: (Window & typeof globalThis) | null): boolean {
  const onLine = view?.navigator?.onLine;
  return typeof onLine === 'boolean' ? onLine : true;
}
