import { Routes } from '@angular/router';
import { PUBLIC_LAYOUT_DATA } from '../public-layout';

/** The route parameter that carries the link's token. */
export const FEEDBACK_TOKEN_PARAM = 'token';

/** The path of a machine's printed feedback link, as the API reports it (`/feedback/{token}`). */
export const FEEDBACK_ROUTE_PREFIX = 'feedback';

/**
 * The public customer feedback page (issue #1412, child of #1424).
 *
 * **No guard of any kind** - no `MsalGuard`, `accountStateGuard`, capability, plan or provider guard,
 * and no `canMatch` - so it opens signed out and signed in alike, a refresh lands on it again
 * (Static Web Apps already serves `index.html` for a deep link), and it never redirects to sign-in,
 * onboarding or the dashboard. It carries `PUBLIC_LAYOUT_DATA`, so the authenticated shell, its
 * banners and its business-context gate are never drawn around it. `app.routes.spec.ts` pins all of
 * that down.
 */
export const feedbackRoutes: Routes = [
  {
    path: `${FEEDBACK_ROUTE_PREFIX}/:${FEEDBACK_TOKEN_PARAM}`,
    title: 'Send feedback · Restockroo',
    data: PUBLIC_LAYOUT_DATA,
    loadComponent: () => import('./feedback-page.component').then((m) => m.FeedbackPageComponent)
  }
];
