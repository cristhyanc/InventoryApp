import { HttpErrorResponse, HttpEventType, HttpInterceptorFn } from '@angular/common/http';
import { inject } from '@angular/core';
import { finalize, tap } from 'rxjs';
import { WriteActivityService } from './write-activity.service';

/** The methods that never change anything, so never hold back a reload (issue #1388). */
const READ_ONLY_METHODS = new Set(['GET', 'HEAD', 'OPTIONS']);

/** Whether a request may change data and so must be finished before the page reloads. */
export function isWriteRequest(method: string): boolean {
  return !READ_ONLY_METHODS.has(method.toUpperCase());
}

/**
 * Counts every write while it is in flight and records whether the last one ended uncertainly
 * (issue #1388), for the update banner's safe reload gate.
 *
 * It observes only: the request and its response pass through unchanged, nothing is retried or
 * replayed, and a 4xx refusal leaves the "uncertain" record as it was, because the server answered
 * and the page already shows that answer.
 */
export const writeActivityInterceptor: HttpInterceptorFn = (req, next) => {
  if (!isWriteRequest(req.method)) {
    return next(req);
  }

  const activity = inject(WriteActivityService);
  activity.writeStarted();
  return next(req).pipe(
    tap({
      next: (event) => {
        if (event.type === HttpEventType.Response && event.ok) {
          activity.writeSucceeded();
        }
      },
      error: (error: unknown) => {
        if (error instanceof HttpErrorResponse && (error.status === 0 || error.status >= 500)) {
          activity.writeOutcomeUncertain();
        }
      }
    }),
    finalize(() => activity.writeFinished())
  );
};
