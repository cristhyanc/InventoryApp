import { DOCUMENT } from '@angular/common';
import { Injectable, InjectionToken, OnDestroy, inject } from '@angular/core';

/**
 * The browser's deferred install prompt (`beforeinstallprompt`). It is not in TypeScript's DOM
 * library because only Chromium-based browsers fire it, so the two members this service uses are
 * declared here.
 */
export interface BeforeInstallPromptEvent extends Event {
  prompt(): Promise<void>;
  readonly userChoice: Promise<{ outcome: 'accepted' | 'dismissed'; platform?: string }>;
}

/**
 * Which help the install dialog shows when there is no browser prompt to call: the iPhone/iPad
 * Safari steps, or the short help for every other browser that never fires `beforeinstallprompt`.
 */
export type InstallHelpKind = 'ios' | 'browser';

/**
 * The one `localStorage` key the install entry uses (issue #1387): `"true"` once the person has
 * dismissed the browser's install prompt. It holds nothing about the person or their business, and
 * it never hides the entry - it only adds a sentence to the help shown afterwards.
 */
export const INSTALL_PROMPT_DISMISSED_KEY = 'restockroo.installPromptDismissed';

/** The parts of `window` the service reads, so a test can hand it a fake one. */
export interface InstallPromptHost {
  addEventListener(type: string, listener: (event: Event) => void): void;
  removeEventListener(type: string, listener: (event: Event) => void): void;
  matchMedia?(query: string): { matches: boolean };
  readonly navigator: { readonly userAgent: string; readonly maxTouchPoints?: number; readonly standalone?: boolean };
  readonly localStorage?: Pick<Storage, 'getItem' | 'setItem' | 'removeItem'>;
}

/** The window the service listens on; `null` where there is none (server rendering). */
export const INSTALL_PROMPT_HOST = new InjectionToken<InstallPromptHost | null>('INSTALL_PROMPT_HOST', {
  providedIn: 'root',
  factory: () => (inject(DOCUMENT).defaultView as InstallPromptHost | null) ?? null
});

/**
 * Whether the browser is Safari on an iPhone, iPad or iPod, where installing is only ever the
 * manual Share, then Add to Home Screen. iPadOS Safari reports a Mac user agent, so a Mac user agent
 * with more than one touch point counts as an iPad. Chrome, Firefox, Edge, Opera and the Google app
 * on iOS identify themselves and are not Safari.
 */
export function isIosSafari(navigator: InstallPromptHost['navigator']): boolean {
  const userAgent = navigator.userAgent ?? '';
  const appleMobile =
    /iPhone|iPad|iPod/.test(userAgent) || (/Macintosh/.test(userAgent) && (navigator.maxTouchPoints ?? 0) > 1);
  return appleMobile && /Safari\//.test(userAgent) && !/CriOS|FxiOS|EdgiOS|OPiOS|GSA\//.test(userAgent);
}

/** Whether this document is already running as the installed app. */
export function isRunningInstalled(host: InstallPromptHost): boolean {
  return host.matchMedia?.('(display-mode: standalone)').matches === true || host.navigator.standalone === true;
}

/**
 * The shared install state behind the **Install Restockroo** entry (issue #1387), used by both the
 * public landing page header and the signed-in user menu so the two can never disagree.
 *
 * - **`beforeinstallprompt`** is kept, never shown: its default (Chrome's own mini-infobar) is
 *   prevented, and the saved event is prompted only when the person chooses the entry. A prompted
 *   event is cleared whatever the outcome, because the browser allows one `prompt()` per event; a
 *   fresh event the browser fires later replaces it.
 * - **No prompt event** means help instead: the iPhone/iPad Safari steps, or short help for any
 *   other browser. The help is a dialog the shell renders once ({@link helpKind}).
 * - **Installed** - running in `display-mode: standalone`, `navigator.standalone`, or after
 *   `appinstalled` - hides the entry everywhere.
 * - A dismissed prompt is remembered under {@link INSTALL_PROMPT_DISMISSED_KEY}, read and written
 *   inside `try`/`catch` because storage can be unavailable; it never hides the entry.
 */
@Injectable({ providedIn: 'root' })
export class InstallPromptService implements OnDestroy {
  /** The help dialog that is open, or `null` when none is. */
  helpKind: InstallHelpKind | null = null;

  private readonly host = inject(INSTALL_PROMPT_HOST);
  private deferredPrompt: BeforeInstallPromptEvent | null = null;
  private installed = false;

  private readonly onBeforeInstallPrompt = (event: Event): void => {
    event.preventDefault();
    this.deferredPrompt = event as BeforeInstallPromptEvent;
  };

  private readonly onAppInstalled = (): void => {
    this.installed = true;
    this.deferredPrompt = null;
    this.helpKind = null;
  };

  constructor() {
    this.host?.addEventListener('beforeinstallprompt', this.onBeforeInstallPrompt);
    this.host?.addEventListener('appinstalled', this.onAppInstalled);
  }

  ngOnDestroy(): void {
    this.host?.removeEventListener('beforeinstallprompt', this.onBeforeInstallPrompt);
    this.host?.removeEventListener('appinstalled', this.onAppInstalled);
  }

  /** Whether the entry is offered: there is a browser window, and it is not the installed app. */
  get isEntryAvailable(): boolean {
    return this.host !== null && !this.installed && !isRunningInstalled(this.host);
  }

  /** Whether choosing the entry will show the browser's own install prompt. */
  get canPrompt(): boolean {
    return this.deferredPrompt !== null;
  }

  /** Whether the person dismissed the browser's install prompt before. */
  get wasPromptDismissed(): boolean {
    try {
      return this.host?.localStorage?.getItem(INSTALL_PROMPT_DISMISSED_KEY) === 'true';
    } catch {
      return false;
    }
  }

  /**
   * What choosing **Install Restockroo** does: the saved browser prompt when there is one, otherwise
   * the help dialog. Nothing ever calls this except that choice.
   */
  async requestInstall(): Promise<void> {
    const host = this.host;
    if (host === null || !this.isEntryAvailable) {
      return;
    }

    const event = this.deferredPrompt;
    if (event === null) {
      this.helpKind = isIosSafari(host.navigator) ? 'ios' : 'browser';
      return;
    }

    // One prompt() per event: clear it before prompting, so a second choice never reuses it.
    this.deferredPrompt = null;
    let outcome: 'accepted' | 'dismissed';
    try {
      await event.prompt();
      outcome = (await event.userChoice).outcome;
    } catch {
      this.helpKind = 'browser';
      return;
    }

    this.rememberDismissal(outcome === 'dismissed');
  }

  closeHelp(): void {
    this.helpKind = null;
  }

  private rememberDismissal(dismissed: boolean): void {
    try {
      if (dismissed) {
        this.host?.localStorage?.setItem(INSTALL_PROMPT_DISMISSED_KEY, 'true');
      } else {
        this.host?.localStorage?.removeItem(INSTALL_PROMPT_DISMISSED_KEY);
      }
    } catch {
      // Storage can be unavailable (private browsing, blocked site data); the note is optional.
    }
  }
}
