import { HttpClient, provideHttpClient, withInterceptors } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { isWriteRequest, writeActivityInterceptor } from './write-activity.interceptor';
import { WriteActivity, WriteActivityService } from './write-activity.service';

describe('writeActivityInterceptor (issue #1388)', () => {
  let http: HttpClient;
  let backend: HttpTestingController;
  let activity: WriteActivityService;

  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [provideHttpClient(withInterceptors([writeActivityInterceptor])), provideHttpClientTesting()]
    });
    http = TestBed.inject(HttpClient);
    backend = TestBed.inject(HttpTestingController);
    activity = TestBed.inject(WriteActivityService);
  });

  afterEach(() => backend.verify());

  const snapshot = (): WriteActivity => activity.snapshot;

  it('treats every method but GET, HEAD and OPTIONS as a write', () => {
    for (const method of ['GET', 'HEAD', 'OPTIONS', 'get']) {
      expect(isWriteRequest(method)).toBe(false);
    }
    for (const method of ['POST', 'PUT', 'PATCH', 'DELETE', 'post']) {
      expect(isWriteRequest(method)).toBe(true);
    }
  });

  it('never counts GET, HEAD or OPTIONS requests', () => {
    http.get('/api/products').subscribe();
    http.head('/api/products').subscribe();
    http.options('/api/products').subscribe();
    expect(snapshot().pendingWrites).toBe(0);
    backend.match('/api/products').forEach((req) => req.flush(null));
    expect(snapshot()).toEqual({ pendingWrites: 0, uncertainWriteId: null });
  });

  it('a failed GET never marks a write as uncertain', () => {
    http.get('/api/products').subscribe({ error: () => undefined });
    backend.expectOne('/api/products').flush(null, { status: 503, statusText: 'Unavailable' });
    expect(snapshot().uncertainWriteId).toBeNull();
  });

  it('counts each write while it is in flight and releases it when it completes', () => {
    http.post('/api/purchases', {}).subscribe();
    http.delete('/api/expenses/3').subscribe();
    expect(snapshot().pendingWrites).toBe(2);

    backend.expectOne('/api/purchases').flush({});
    expect(snapshot().pendingWrites).toBe(1);
    backend.expectOne('/api/expenses/3').flush({});
    expect(snapshot().pendingWrites).toBe(0);
  });

  it('releases the count when a write fails or is cancelled', () => {
    http.put('/api/products/1', {}).subscribe({ error: () => undefined });
    const cancelled = http.patch('/api/products/2', {}).subscribe();
    expect(snapshot().pendingWrites).toBe(2);

    backend.expectOne('/api/products/1').flush(null, { status: 400, statusText: 'Bad Request' });
    cancelled.unsubscribe();
    backend.expectOne('/api/products/2');
    expect(snapshot().pendingWrites).toBe(0);
  });

  it('marks the last write uncertain after status 0 (no response) or a 5xx, and not after a 4xx', () => {
    http.post('/api/a', {}).subscribe({ error: () => undefined });
    backend.expectOne('/api/a').error(new ProgressEvent('error'));
    const first = snapshot().uncertainWriteId;
    expect(first).not.toBeNull();

    http.post('/api/b', {}).subscribe({ error: () => undefined });
    backend.expectOne('/api/b').flush(null, { status: 502, statusText: 'Bad Gateway' });
    const second = snapshot().uncertainWriteId;
    expect(second).not.toBeNull();
    expect(second).not.toBe(first);

    http.post('/api/c', {}).subscribe({ error: () => undefined });
    backend.expectOne('/api/c').flush(null, { status: 409, statusText: 'Conflict' });
    expect(snapshot().uncertainWriteId).toBe(second);
  });

  it('clears the uncertain mark when a later write succeeds', () => {
    http.post('/api/a', {}).subscribe({ error: () => undefined });
    backend.expectOne('/api/a').flush(null, { status: 500, statusText: 'Server Error' });
    expect(snapshot().uncertainWriteId).not.toBeNull();

    http.post('/api/a', {}).subscribe();
    backend.expectOne('/api/a').flush({});
    expect(snapshot().uncertainWriteId).toBeNull();
  });

  it('sends each write exactly once and passes the response through unchanged', () => {
    const received: unknown[] = [];
    http.post('/api/a', { n: 1 }).subscribe({ next: (body) => received.push(body), error: () => undefined });
    const request = backend.expectOne('/api/a');
    expect(request.request.body).toEqual({ n: 1 });
    request.flush({ ok: true });
    expect(received).toEqual([{ ok: true }]);

    http.post('/api/b', {}).subscribe({ error: () => undefined });
    backend.expectOne('/api/b').flush(null, { status: 503, statusText: 'Unavailable' });
    // Nothing is retried after the failure.
    backend.expectNone('/api/b');
  });
});
