/**
 * Test support for issue #1391: stubs `navigator.onLine` on the real jsdom window and raises the
 * window's own `online`/`offline` events, so the specs exercise the same listeners the browser
 * drives. Call `restore()` (or `restoreNavigatorOnLine()`) after each test.
 */
export interface ConnectionStub {
  /** Changes what `navigator.onLine` reports and raises the matching window event. */
  goOffline(): void;
  goOnline(): void;
  restore(): void;
}

export function stubNavigatorOnLine(initiallyOnline: boolean): ConnectionStub {
  let onLine = initiallyOnline;
  const spy = jest.spyOn(window.navigator, 'onLine', 'get').mockImplementation(() => onLine);

  return {
    goOffline(): void {
      onLine = false;
      window.dispatchEvent(new Event('offline'));
    },
    goOnline(): void {
      onLine = true;
      window.dispatchEvent(new Event('online'));
    },
    restore(): void {
      spy.mockRestore();
    }
  };
}
