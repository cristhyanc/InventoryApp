import { HttpClient, HttpErrorResponse } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable, catchError, map, of } from 'rxjs';
import { PUBLIC_API_PATH } from '../../auth-config';
import { ConfigService } from '../../services/config.service';
import { FeedbackSubmissionBody } from './feedback-draft';

/** What a lookup of a feedback link came back with. */
export type FeedbackLookupOutcome =
  | { kind: 'found'; publicLabel: string }
  /** Every unavailable case - unknown, turned off, replaced, inactive machine, inactive business. */
  | { kind: 'unavailable' }
  /** No answer at all: the request never reached the API (offline, DNS, a dropped connection). */
  | { kind: 'network' }
  | { kind: 'error' };

/** What sending a draft came back with. */
export type FeedbackSubmitOutcome =
  | { kind: 'accepted' }
  | { kind: 'unavailable' }
  /** The server's own refusal sentence, which repeats nothing the customer typed. */
  | { kind: 'invalid'; detail: string | null }
  /** `429`, with the `Retry-After` the API sends, in seconds, when it sent a usable one. */
  | { kind: 'throttled'; retryAfterSeconds: number | null }
  | { kind: 'network' }
  | { kind: 'error' };

/**
 * The two anonymous customer feedback calls (issues #1425 and #1412), and nothing else.
 *
 * Both go to `{apiBaseUrl}/public/feedback/...`, the one prefix `buildProtectedResourceMap`
 * excludes from MSAL's token and `classifyMemberRequest` classifies as `public`, so neither carries
 * an `Authorization`, support-session or role-preview header whoever is signed in. The link's token
 * travels in the JSON body - never the path or the query - which is how the API keeps it out of
 * every request log.
 *
 * Each call answers an outcome rather than throwing, so the page decides what each one looks like
 * and no refusal can escape as an unhandled error. Nothing here retries, caches or stores anything.
 */
@Injectable({ providedIn: 'root' })
export class PublicFeedbackService {
  private readonly http = inject(HttpClient);
  private readonly config = inject(ConfigService);

  lookup(token: string): Observable<FeedbackLookupOutcome> {
    return this.http.post<{ publicLabel: string }>(this.url('lookup'), { token }).pipe(
      map((response): FeedbackLookupOutcome => {
        const label = typeof response?.publicLabel === 'string' ? response.publicLabel.trim() : '';
        return label.length > 0 ? { kind: 'found', publicLabel: label } : { kind: 'error' };
      }),
      catchError((error: unknown) => of(lookupFailure(error)))
    );
  }

  submit(body: FeedbackSubmissionBody): Observable<FeedbackSubmitOutcome> {
    return this.http.post(this.url('submissions'), body).pipe(
      map((): FeedbackSubmitOutcome => ({ kind: 'accepted' })),
      catchError((error: unknown) => of(submitFailure(error)))
    );
  }

  private url(endpoint: 'lookup' | 'submissions'): string {
    return `${this.config.apiBaseUrl}/${PUBLIC_API_PATH}/feedback/${endpoint}`;
  }
}

function lookupFailure(error: unknown): FeedbackLookupOutcome {
  if (!(error instanceof HttpErrorResponse)) {
    return { kind: 'error' };
  }
  if (error.status === 0) {
    return { kind: 'network' };
  }
  // A 400 is a token the API could not even read (for example one far too long), which for the
  // customer is the same thing as an unknown one: the link does not work.
  return error.status === 404 || error.status === 400 ? { kind: 'unavailable' } : { kind: 'error' };
}

function submitFailure(error: unknown): FeedbackSubmitOutcome {
  if (!(error instanceof HttpErrorResponse)) {
    return { kind: 'error' };
  }

  switch (error.status) {
    case 0:
      return { kind: 'network' };
    case 404:
      return { kind: 'unavailable' };
    case 400: {
      const detail = (error.error as { detail?: unknown } | null)?.detail;
      return { kind: 'invalid', detail: typeof detail === 'string' && detail.trim().length > 0 ? detail : null };
    }
    case 429:
      return { kind: 'throttled', retryAfterSeconds: retryAfterSeconds(error.headers.get('Retry-After')) };
    default:
      return { kind: 'error' };
  }
}

/** `Retry-After` as a whole number of seconds; the API only ever sends that form. */
function retryAfterSeconds(header: string | null): number | null {
  if (header === null || !/^\d+$/.test(header.trim())) {
    return null;
  }
  const seconds = Number(header.trim());
  return seconds > 0 ? seconds : null;
}
