import { HttpClient, provideHttpClient, withInterceptors } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { AppUpdatePrompt, AppUpdateService } from './app-update.service';
import { FakeSwUpdate, provideFakeUpdates } from './app-update.spec-helpers';
import { writeActivityInterceptor } from './write-activity.interceptor';

describe('AppUpdateService (issue #1388)', () => {
  let sw: FakeSwUpdate;
  let reload: jest.Mock;
  let http: HttpClient;
  let backend: HttpTestingController;
  let prompt: AppUpdatePrompt | null;

  function setUp(isEnabled = true): AppUpdateService {
    sw = new FakeSwUpdate(isEnabled);
    reload = jest.fn();
    TestBed.configureTestingModule({
      providers: [
        provideHttpClient(withInterceptors([writeActivityInterceptor])),
        provideHttpClientTesting(),
        ...provideFakeUpdates(sw, reload)
      ]
    });
    http = TestBed.inject(HttpClient);
    backend = TestBed.inject(HttpTestingController);
    const service = TestBed.inject(AppUpdateService);
    service.prompt$.subscribe((value) => (prompt = value));
    return service;
  }

  afterEach(() => backend.verify());

  it('offers nothing and never reloads until a new version is ready', () => {
    const service = setUp();
    expect(prompt).toBeNull();
    service.requestReload();
    expect(reload).not.toHaveBeenCalled();
  });

  it('ignores the worker entirely when it is disabled', () => {
    const service = setUp(false);
    sw.versionReady();
    sw.broken();
    expect(prompt).toBeNull();
    service.requestReload();
    expect(reload).not.toHaveBeenCalled();
  });

  it('offers a reload on VERSION_READY and does not reload until Reload is pressed', () => {
    const service = setUp();
    sw.versionUpdates.next({ type: 'VERSION_DETECTED', version: { hash: 'new' } });
    expect(prompt).toBeNull();

    sw.versionReady();
    expect(prompt).toEqual({ kind: 'ready', saving: false, confirmingUncertainWrite: false });
    expect(reload).not.toHaveBeenCalled();

    service.requestReload();
    expect(reload).toHaveBeenCalledTimes(1);
  });

  it('refuses to reload while a write is in flight, and allows it once the write completes', () => {
    const service = setUp();
    sw.versionReady();

    http.post('/api/purchases', {}).subscribe();
    expect(prompt?.saving).toBe(true);
    service.requestReload();
    expect(reload).not.toHaveBeenCalled();

    backend.expectOne('/api/purchases').flush({});
    expect(prompt?.saving).toBe(false);
    service.requestReload();
    expect(reload).toHaveBeenCalledTimes(1);
  });

  it('never lets a GET block the reload', () => {
    const service = setUp();
    sw.versionReady();
    http.get('/api/products').subscribe();
    expect(prompt?.saving).toBe(false);
    service.requestReload();
    expect(reload).toHaveBeenCalledTimes(1);
    backend.expectOne('/api/products').flush([]);
  });

  for (const [label, fail] of [
    ['no response (status 0)', (req: ReturnType<HttpTestingController['expectOne']>) => req.error(new ProgressEvent('error'))],
    ['a 5xx', (req: ReturnType<HttpTestingController['expectOne']>) => req.flush(null, { status: 500, statusText: 'Server Error' })]
  ] as const) {
    it(`after a write with ${label}, the first Reload warns and only the second reloads`, () => {
      const service = setUp();
      sw.versionReady();
      http.put('/api/products/4', {}).subscribe({ error: () => undefined });
      fail(backend.expectOne('/api/products/4'));

      service.requestReload();
      expect(reload).not.toHaveBeenCalled();
      expect(prompt?.confirmingUncertainWrite).toBe(true);

      service.requestReload();
      expect(reload).toHaveBeenCalledTimes(1);
    });
  }

  it('a later successful write clears the warning, so one tap reloads again', () => {
    const service = setUp();
    sw.versionReady();
    http.post('/api/a', {}).subscribe({ error: () => undefined });
    backend.expectOne('/api/a').flush(null, { status: 503, statusText: 'Unavailable' });
    service.requestReload();
    expect(prompt?.confirmingUncertainWrite).toBe(true);

    http.post('/api/a', {}).subscribe();
    backend.expectOne('/api/a').flush({});
    expect(prompt?.confirmingUncertainWrite).toBe(false);

    service.requestReload();
    expect(reload).toHaveBeenCalledTimes(1);
  });

  it('a new uncertain failure after the warning needs its own confirmation', () => {
    const service = setUp();
    sw.versionReady();
    http.post('/api/a', {}).subscribe({ error: () => undefined });
    backend.expectOne('/api/a').flush(null, { status: 500, statusText: 'Server Error' });
    service.requestReload();

    http.post('/api/b', {}).subscribe({ error: () => undefined });
    backend.expectOne('/api/b').error(new ProgressEvent('error'));
    expect(prompt?.confirmingUncertainWrite).toBe(false);

    service.requestReload();
    expect(reload).not.toHaveBeenCalled();
    service.requestReload();
    expect(reload).toHaveBeenCalledTimes(1);
  });

  it('a 4xx refusal does not ask for the extra confirmation', () => {
    const service = setUp();
    sw.versionReady();
    http.post('/api/a', {}).subscribe({ error: () => undefined });
    backend.expectOne('/api/a').flush(null, { status: 400, statusText: 'Bad Request' });
    service.requestReload();
    expect(reload).toHaveBeenCalledTimes(1);
  });

  it('on unrecoverable asks for a reload through the same safe gate', () => {
    const service = setUp();
    sw.broken();
    expect(prompt).toEqual({ kind: 'unrecoverable', saving: false, confirmingUncertainWrite: false });
    expect(reload).not.toHaveBeenCalled();

    http.delete('/api/expenses/1').subscribe({ error: () => undefined });
    service.requestReload();
    expect(reload).not.toHaveBeenCalled();
    backend.expectOne('/api/expenses/1').flush(null, { status: 504, statusText: 'Timeout' });

    service.requestReload();
    expect(reload).not.toHaveBeenCalled();
    expect(prompt?.confirmingUncertainWrite).toBe(true);
    service.requestReload();
    expect(reload).toHaveBeenCalledTimes(1);
  });

  it('a later VERSION_READY does not hide an unrecoverable state', () => {
    setUp();
    sw.broken();
    sw.versionReady();
    expect(prompt?.kind).toBe('unrecoverable');
  });
});
