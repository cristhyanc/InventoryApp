import { BeforeInstallPromptEvent, InstallPromptHost } from './install-prompt.service';

export const IPHONE_SAFARI =
  'Mozilla/5.0 (iPhone; CPU iPhone OS 18_1 like Mac OS X) AppleWebKit/605.1.15 (KHTML, like Gecko) Version/18.1 Mobile/15E148 Safari/604.1';
export const IPAD_SAFARI_DESKTOP_UA =
  'Mozilla/5.0 (Macintosh; Intel Mac OS X 10_15_7) AppleWebKit/605.1.15 (KHTML, like Gecko) Version/18.1 Safari/605.1.15';
export const IPHONE_CHROME =
  'Mozilla/5.0 (iPhone; CPU iPhone OS 18_1 like Mac OS X) AppleWebKit/605.1.15 (KHTML, like Gecko) CriOS/131.0.6778.73 Mobile/15E148 Safari/604.1';
export const DESKTOP_FIREFOX = 'Mozilla/5.0 (Windows NT 10.0; Win64; x64; rv:133.0) Gecko/20100101 Firefox/133.0';
export const ANDROID_CHROME =
  'Mozilla/5.0 (Linux; Android 14; Pixel 8) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Mobile Safari/537.36';

export interface FakeHostOptions {
  userAgent?: string;
  maxTouchPoints?: number;
  standaloneDisplay?: boolean;
  navigatorStandalone?: boolean;
  storage?: Map<string, string> | 'throws';
}

/** A stand-in for `window`: a real `EventTarget` with a stubbed `matchMedia`, navigator and storage. */
export class FakeInstallHost extends EventTarget implements InstallPromptHost {
  readonly navigator: { userAgent: string; maxTouchPoints: number; standalone?: boolean };
  readonly localStorage: Pick<Storage, 'getItem' | 'setItem' | 'removeItem'>;
  standaloneDisplay: boolean;
  readonly mediaQueries: string[] = [];

  constructor(options: FakeHostOptions = {}) {
    super();
    this.navigator = {
      userAgent: options.userAgent ?? DESKTOP_FIREFOX,
      maxTouchPoints: options.maxTouchPoints ?? 0,
      standalone: options.navigatorStandalone
    };
    this.standaloneDisplay = options.standaloneDisplay ?? false;
    const storage = options.storage ?? new Map<string, string>();
    this.localStorage =
      storage === 'throws'
        ? {
            getItem: () => {
              throw new Error('storage blocked');
            },
            setItem: () => {
              throw new Error('storage blocked');
            },
            removeItem: () => {
              throw new Error('storage blocked');
            }
          }
        : {
            getItem: (key) => storage.get(key) ?? null,
            setItem: (key, value) => {
              storage.set(key, value);
            },
            removeItem: (key) => {
              storage.delete(key);
            }
          };
  }

  matchMedia(query: string): { matches: boolean } {
    this.mediaQueries.push(query);
    return { matches: query === '(display-mode: standalone)' && this.standaloneDisplay };
  }
}

export interface FakePromptEvent extends BeforeInstallPromptEvent {
  readonly promptCalls: number;
}

/** Dispatches a fake `beforeinstallprompt` on the host whose `userChoice` resolves to `outcome`. */
export function fireBeforeInstallPrompt(host: FakeInstallHost, outcome: 'accepted' | 'dismissed' = 'accepted'): FakePromptEvent {
  const event = new Event('beforeinstallprompt', { cancelable: true }) as Event & { promptCalls: number };
  let resolveChoice: (choice: { outcome: 'accepted' | 'dismissed' }) => void = () => undefined;
  const userChoice = new Promise<{ outcome: 'accepted' | 'dismissed' }>((resolve) => (resolveChoice = resolve));
  event.promptCalls = 0;
  Object.assign(event, {
    userChoice,
    prompt: jest.fn(() => {
      event.promptCalls++;
      resolveChoice({ outcome });
      return Promise.resolve();
    })
  });
  host.dispatchEvent(event);
  return event as unknown as FakePromptEvent;
}
