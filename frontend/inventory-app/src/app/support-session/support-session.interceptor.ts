import { HttpErrorResponse, HttpInterceptorFn } from '@angular/common/http';
import { inject } from '@angular/core';
import { EMPTY, catchError, filter, tap, throwError } from 'rxjs';
import { classifyMemberRequest } from '../access/member-endpoint';
import { ConfigService } from '../services/config.service';
import { SUPPORT_SESSION_HEADER, SupportSessionService } from './support-session.service';

/** `SupportSessionErrorCodes.SessionEnded`: the one code a presented session can be refused with. */
const SESSION_ENDED_CODE = 'support_session_ended';

function isSessionEndedRefusal(error: HttpErrorResponse): boolean {
  const body = error.error as { code?: string } | null | undefined;
  return body?.code === SESSION_ENDED_CODE;
}

/**
 * Joins the Super Admin's support session, and discards whatever it is no longer current for
 * (issues #553 and #669).
 *
 * **Attaches the header while a session is active**, and only to a request this application's own
 * API would read it from: `classifyMemberRequest`'s `platform-admin` kind is the support-session
 * control surface itself (`/api/super-admin/support-sessions/*`, reached as the administrator and
 * never inside a session - docs/architecture.md § Support sessions: the store and the control
 * endpoints), the diagnostics probe beside it and, since issue #673, the Super Admin businesses
 * surface, so none of them carries the header, and `non-api` requests - static assets, MSAL's own
 * traffic - never did either, and since issue #1412 neither does a `public` request (the anonymous
 * customer feedback routes, `/api/public/*`), which names no business at all. The API reaches the same conclusion for all three on its own:
 * `BusinessScopeMiddleware` decides a `PlatformDiagnosticsEndpointAttribute` endpoint before it
 * resolves a session at all, so the header was never read on one.
 *
 * **Captures the business context of every request it lets through, and discards every answer from
 * a context that no longer exists.** `SupportSessionService.captureRequestContext()` is taken
 * before the request is sent - for a request made with no session as much as for one presenting an
 * id, because an ordinary-context answer arriving into a support view is the same defect the other
 * way round (issue #669) - and `isCurrentContext` is asked again when the answer arrives. A session
 * started, ended or replaced meanwhile, a tab learning it cannot present the session, and a change
 * of signed-in identity all supersede it, and a superseded answer leaves the caller with neither a
 * value nor an error - exactly `EMPTY` would.
 *
 * **The comparison happens before anything reacts to the answer.** This interceptor is installed
 * innermost (`app.config.ts`), so discarding here keeps a superseded answer away from the page, the
 * capability and account-state caches and the global `403` notice; and the one reaction it performs
 * itself - `support_session_ended` ending the session - is gated on the same comparison, so one
 * session's delayed refusal can no longer end whichever session happens to be current when it
 * lands. A refusal of the context that is still current does end it, and the caller is told nothing
 * either way, because the session it asked under is over.
 */
export const supportSessionInterceptor: HttpInterceptorFn = (req, next) => {
  const session = inject(SupportSessionService);
  const config = inject(ConfigService);

  const kind = classifyMemberRequest(req.url, config.apiBaseUrl);
  if (kind === 'non-api' || kind === 'platform-admin' || kind === 'public') {
    return next(req);
  }

  const context = session.captureRequestContext();
  const outgoing =
    context.sessionId === null ? req : req.clone({ setHeaders: { [SUPPORT_SESSION_HEADER]: context.sessionId } });

  return next(outgoing).pipe(
    tap({
      error: (error: unknown) => {
        if (
          context.sessionId !== null &&
          session.isCurrentContext(context) &&
          error instanceof HttpErrorResponse &&
          error.status === 403 &&
          isSessionEndedRefusal(error)
        ) {
          // Ending the session supersedes this request's own context, which is what leaves the
          // caller with neither a value nor an error below: the session it asked under is over.
          session.handleSessionEndedSignal();
        }
      }
    }),
    filter(() => session.isCurrentContext(context)),
    catchError((error: unknown) => (session.isCurrentContext(context) ? throwError(() => error) : EMPTY))
  );
};
