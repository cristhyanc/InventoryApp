import { Injectable } from '@angular/core';
import { BehaviorSubject, Observable } from 'rxjs';

/**
 * What the app's writes are doing right now, as the safe reload gate reads it (issue #1388).
 *
 * - `pendingWrites`: requests that are not GET/HEAD/OPTIONS and have not finished yet.
 * - `uncertainWriteId`: set when the most recent finished write failed with no response (status 0)
 *   or a server error (5xx), so it is not known whether the change was saved; `null` once a later
 *   write succeeds. Each such failure gets a new id, so a confirmation given for one failure never
 *   covers the next.
 */
export interface WriteActivity {
  readonly pendingWrites: number;
  readonly uncertainWriteId: number | null;
}

/**
 * The one global record of in-flight and failed writes (issue #1388), fed only by
 * `writeActivityInterceptor`. It never retries, resends or cancels a request; it only counts them,
 * so the update banner can refuse to reload the page while a change is being saved.
 */
@Injectable({ providedIn: 'root' })
export class WriteActivityService {
  private readonly state = new BehaviorSubject<WriteActivity>({ pendingWrites: 0, uncertainWriteId: null });
  private nextFailureId = 1;

  readonly activity$: Observable<WriteActivity> = this.state.asObservable();

  get snapshot(): WriteActivity {
    return this.state.value;
  }

  writeStarted(): void {
    this.update({ pendingWrites: this.state.value.pendingWrites + 1 });
  }

  writeFinished(): void {
    this.update({ pendingWrites: Math.max(0, this.state.value.pendingWrites - 1) });
  }

  /** A write the server answered with success: whatever was uncertain before is now superseded. */
  writeSucceeded(): void {
    this.update({ uncertainWriteId: null });
  }

  /** A write with no response (status 0) or a 5xx: the change may or may not have been saved. */
  writeOutcomeUncertain(): void {
    this.update({ uncertainWriteId: this.nextFailureId++ });
  }

  private update(change: Partial<WriteActivity>): void {
    this.state.next({ ...this.state.value, ...change });
  }
}
