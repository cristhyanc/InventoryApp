import { DOCUMENT } from '@angular/common';
import { DestroyRef, Injectable, InjectionToken, inject } from '@angular/core';
import { SwUpdate, VersionReadyEvent } from '@angular/service-worker';
import { BehaviorSubject, Observable, combineLatest, distinctUntilChanged, filter, map } from 'rxjs';
import { WriteActivityService } from './write-activity.service';

/**
 * Reloads the page. The one place the update banner reloads from (issue #1388): a plain
 * `location.reload()`, so every page's own `beforeunload` guard still runs and can still keep
 * unsaved work, and nothing is retried or resent.
 */
export const RELOAD_PAGE = new InjectionToken<() => void>('RELOAD_PAGE', {
  providedIn: 'root',
  factory: () => {
    const view = inject(DOCUMENT).defaultView;
    return () => view?.location.reload();
  }
});

/** Why the banner is asking for a reload. */
export type AppUpdateKind = 'ready' | 'unrecoverable';

/** What the update banner shows, or `null` while there is nothing to reload for. */
export interface AppUpdatePrompt {
  readonly kind: AppUpdateKind;
  /** A write is in flight: Reload is disabled until it finishes. */
  readonly saving: boolean;
  /** The last write may not have been saved and Reload was pressed once: the next press reloads. */
  readonly confirmingUncertainWrite: boolean;
}

/**
 * New-version handling for the installed app (issue #1388), and the one safe reload gate.
 *
 * On `VERSION_READY` it offers a reload; on `unrecoverable` it asks for one. It never reloads by
 * itself: {@link requestReload} is called only from the person's tap, and before reloading it checks
 * the global write record. While any write is in flight the reload is refused. When the most recent
 * write ended with no response or a 5xx, the first tap only asks the person to check that change,
 * and a second tap reloads. Without a service worker (development, `e2e`, an unsupported browser)
 * `SwUpdate` is disabled and nothing is ever offered.
 */
@Injectable({ providedIn: 'root' })
export class AppUpdateService {
  private readonly writes = inject(WriteActivityService);
  private readonly reloadPage = inject(RELOAD_PAGE);
  private readonly update = new BehaviorSubject<AppUpdateKind | null>(null);
  /** The uncertain write the person has already been warned about once. */
  private readonly warnedWriteId = new BehaviorSubject<number | null>(null);

  readonly prompt$: Observable<AppUpdatePrompt | null> = combineLatest([
    this.update,
    this.writes.activity$,
    this.warnedWriteId
  ]).pipe(
    map(([kind, activity, warnedWriteId]) =>
      kind === null
        ? null
        : {
            kind,
            saving: activity.pendingWrites > 0,
            confirmingUncertainWrite: activity.uncertainWriteId !== null && activity.uncertainWriteId === warnedWriteId
          }
    ),
    distinctUntilChanged(
      (a, b) =>
        a === b ||
        (a !== null &&
          b !== null &&
          a.kind === b.kind &&
          a.saving === b.saving &&
          a.confirmingUncertainWrite === b.confirmingUncertainWrite)
    )
  );

  constructor() {
    const swUpdate = inject(SwUpdate, { optional: true });
    if (!swUpdate?.isEnabled) {
      return;
    }

    const ready = swUpdate.versionUpdates
      .pipe(filter((event): event is VersionReadyEvent => event.type === 'VERSION_READY'))
      .subscribe(() => {
        // A broken version still needs the same reload; a newer download does not make it usable.
        if (this.update.value !== 'unrecoverable') {
          this.update.next('ready');
        }
      });
    const unrecoverable = swUpdate.unrecoverable.subscribe(() => this.update.next('unrecoverable'));

    inject(DestroyRef).onDestroy(() => {
      ready.unsubscribe();
      unrecoverable.unsubscribe();
    });
  }

  /**
   * The person pressed Reload. Reloads only when nothing is being saved and any uncertain last
   * write has already been pointed out once; otherwise does nothing, or shows that warning.
   */
  requestReload(): void {
    if (this.update.value === null) {
      return;
    }

    const activity = this.writes.snapshot;
    if (activity.pendingWrites > 0) {
      return;
    }

    if (activity.uncertainWriteId !== null && this.warnedWriteId.value !== activity.uncertainWriteId) {
      this.warnedWriteId.next(activity.uncertainWriteId);
      return;
    }

    this.reloadPage();
  }
}
