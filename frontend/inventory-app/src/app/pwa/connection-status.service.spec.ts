import { TestBed } from '@angular/core/testing';
import { ConnectionStatusService } from './connection-status.service';
import { ConnectionStub, stubNavigatorOnLine } from './connection-status.spec-helpers';

describe('ConnectionStatusService (issue #1391)', () => {
  let connection: ConnectionStub;

  afterEach(() => {
    TestBed.resetTestingModule();
    connection.restore();
    jest.restoreAllMocks();
  });

  function create(initiallyOnline: boolean): ConnectionStatusService {
    connection = stubNavigatorOnLine(initiallyOnline);
    TestBed.configureTestingModule({});
    return TestBed.inject(ConnectionStatusService);
  }

  function collect(service: ConnectionStatusService): boolean[] {
    const seen: boolean[] = [];
    service.online$.subscribe((online) => seen.push(online));
    return seen;
  }

  it('starts online when the browser reports a connection', () => {
    const service = create(true);

    expect(service.isOnline).toBe(true);
    expect(collect(service)).toEqual([true]);
  });

  it('starts offline when the browser reports none', () => {
    const service = create(false);

    expect(service.isOnline).toBe(false);
    expect(collect(service)).toEqual([false]);
  });

  it('follows the offline and online events', () => {
    const service = create(true);
    const seen = collect(service);

    connection.goOffline();
    expect(service.isOnline).toBe(false);
    connection.goOnline();
    expect(service.isOnline).toBe(true);

    expect(seen).toEqual([true, false, true]);
  });

  it('emits only actual changes, so a repeated event is not a new state', () => {
    const service = create(true);
    const seen = collect(service);

    window.dispatchEvent(new Event('online'));
    connection.goOffline();
    window.dispatchEvent(new Event('offline'));

    expect(seen).toEqual([true, false]);
  });

  it('is one shared instance with one pair of window listeners, however many read it', () => {
    const add = jest.spyOn(window, 'addEventListener');
    const service = create(true);

    collect(service);
    collect(service);

    expect(TestBed.inject(ConnectionStatusService)).toBe(service);
    const registered = add.mock.calls.map(([type]) => type).filter((type) => type === 'online' || type === 'offline');
    expect(registered).toEqual(['online', 'offline']);
  });

  it('removes its listeners when the application is torn down, and stops following events', () => {
    const remove = jest.spyOn(window, 'removeEventListener');
    const service = create(true);
    const seen = collect(service);

    TestBed.resetTestingModule();
    const removed = remove.mock.calls.map(([type]) => type).filter((type) => type === 'online' || type === 'offline');
    expect(removed).toEqual(['online', 'offline']);

    connection.goOffline();
    expect(seen).toEqual([true]);
  });

  it('never reloads, navigates or calls the network when the connection changes', () => {
    const fetchSpy = jest.fn();
    const originalFetch = (window as { fetch?: unknown }).fetch;
    (window as { fetch?: unknown }).fetch = fetchSpy;
    try {
      const service = create(false);
      collect(service);
      const href = window.location.href;

      connection.goOnline();
      connection.goOffline();
      connection.goOnline();

      expect(fetchSpy).not.toHaveBeenCalled();
      expect(window.location.href).toBe(href);
    } finally {
      (window as { fetch?: unknown }).fetch = originalFetch;
    }
  });
});
