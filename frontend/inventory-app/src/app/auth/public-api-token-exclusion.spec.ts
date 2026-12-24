import { HTTP_INTERCEPTORS, HttpClient, provideHttpClient, withInterceptors, withInterceptorsFromDi } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import {
  MSAL_INTERCEPTOR_CONFIG,
  MsalBroadcastService,
  MsalInterceptor,
  MsalInterceptorConfiguration,
  MsalService
} from '@azure/msal-angular';
import { AccountInfo, InteractionStatus, InteractionType } from '@azure/msal-browser';
import { BehaviorSubject, of } from 'rxjs';
import { buildProtectedResourceMap, inventoryApiScope } from '../auth-config';
import { PreviewRole, ROLE_PREVIEW_HEADER } from '../role-preview/role-preview';
import { rolePreviewInterceptor } from '../role-preview/role-preview.interceptor';
import { RolePreviewService } from '../role-preview/role-preview.service';
import { ConfigService } from '../services/config.service';
import { ToastService } from '../services/toast.service';
import { supportSessionInterceptor } from '../support-session/support-session.interceptor';
import { SUPPORT_SESSION_HEADER, SupportSessionService } from '../support-session/support-session.service';

const account = { homeAccountId: 'dana', username: 'dana@example.invalid', name: 'Dana' } as AccountInfo;

const silentLogger = { verbose: () => undefined, info: () => undefined, infoPii: () => undefined, error: () => undefined, warning: () => undefined };

interface Harness {
  http: HttpClient;
  httpMock: HttpTestingController;
  acquireTokenSilent: jest.Mock;
}

/**
 * The real `MsalInterceptor`, over the real protected-resource map, with somebody signed in who has
 * a token to give - plus the real support-session and role-preview interceptors with a session and
 * a preview both active. Only MSAL's own service and the two state services are doubles: what this
 * file proves is which request each interceptor decorates, not how a token or a session is obtained.
 */
function configure(apiBaseUrl: string): Harness {
  const acquireTokenSilent = jest.fn(() => of({ accessToken: 'signed-in-token' }));
  const role: PreviewRole = 'Operator';

  TestBed.configureTestingModule({
    providers: [
      provideRouter([]),
      provideHttpClient(withInterceptors([rolePreviewInterceptor, supportSessionInterceptor]), withInterceptorsFromDi()),
      provideHttpClientTesting(),
      { provide: HTTP_INTERCEPTORS, useClass: MsalInterceptor, multi: true },
      {
        provide: MSAL_INTERCEPTOR_CONFIG,
        useValue: {
          interactionType: InteractionType.Redirect,
          protectedResourceMap: buildProtectedResourceMap(apiBaseUrl)
        } satisfies MsalInterceptorConfiguration
      },
      {
        provide: MsalService,
        useValue: {
          instance: { getActiveAccount: () => account, getAllAccounts: () => [account] },
          acquireTokenSilent,
          getLogger: () => silentLogger
        }
      },
      { provide: MsalBroadcastService, useValue: { inProgress$: new BehaviorSubject(InteractionStatus.None) } },
      { provide: ConfigService, useValue: { apiBaseUrl } },
      { provide: ToastService, useValue: { error: jest.fn() } },
      { provide: RolePreviewService, useValue: { currentRole: () => role, handleRefusedPreview: jest.fn() } },
      {
        provide: SupportSessionService,
        useValue: {
          captureRequestContext: () => ({ sessionId: 'session-abc', generation: 1 }),
          isCurrentContext: () => true,
          handleSessionEndedSignal: jest.fn()
        }
      }
    ]
  });

  return { http: TestBed.inject(HttpClient), httpMock: TestBed.inject(HttpTestingController), acquireTokenSilent };
}

/**
 * Issue #1412: the two anonymous customer feedback calls send no `Authorization` header - and no
 * support-session or role-preview header - **even when somebody is signed in**, while every other
 * API call still gets all three exactly as before.
 */
describe('the public API is excluded from token attachment (issue #1412)', () => {
  afterEach(() => {
    TestBed.inject(HttpTestingController).verify();
    TestBed.resetTestingModule();
  });

  describe.each([
    ['the local dev proxy', '/api'],
    ['a deployed API origin', 'https://example-api.azurewebsites.net/api']
  ])('with %s', (_name, apiBaseUrl) => {
    it.each(['public/feedback/lookup', 'public/feedback/submissions'])(
      'sends POST %s with no Authorization, support-session or role-preview header, and asks MSAL for no token',
      (endpoint) => {
        const harness = configure(apiBaseUrl);
        const url = `${apiBaseUrl}/${endpoint}`;

        harness.http.post(url, { token: 'synthetic-token' }).subscribe();

        const request = harness.httpMock.expectOne(url);
        expect(request.request.headers.has('Authorization')).toBe(false);
        expect(request.request.headers.has(SUPPORT_SESSION_HEADER)).toBe(false);
        expect(request.request.headers.has(ROLE_PREVIEW_HEADER)).toBe(false);
        expect(harness.acquireTokenSilent).not.toHaveBeenCalled();
        request.flush({});
      }
    );

    it('still attaches the signed-in token, and both headers, to an ordinary API call', () => {
      const harness = configure(apiBaseUrl);
      const url = `${apiBaseUrl}/dashboard/summary`;

      harness.http.get(url).subscribe();

      const request = harness.httpMock.expectOne(url);
      expect(request.request.headers.get('Authorization')).toBe('Bearer signed-in-token');
      expect(request.request.headers.get(SUPPORT_SESSION_HEADER)).toBe('session-abc');
      expect(request.request.headers.get(ROLE_PREVIEW_HEADER)).toBe('Operator');
      expect(harness.acquireTokenSilent).toHaveBeenCalledWith(expect.objectContaining({ scopes: [inventoryApiScope] }));
      request.flush({});
    });

    it('still protects an endpoint whose name merely starts with "public"', () => {
      const harness = configure(apiBaseUrl);
      const url = `${apiBaseUrl}/publications`;

      harness.http.get(url).subscribe();

      const request = harness.httpMock.expectOne(url);
      expect(request.request.headers.get('Authorization')).toBe('Bearer signed-in-token');
      request.flush({});
    });
  });
});
