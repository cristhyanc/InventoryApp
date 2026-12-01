import { TestBed } from '@angular/core/testing';
import {
  ANDROID_CHROME,
  DESKTOP_FIREFOX,
  FakeHostOptions,
  FakeInstallHost,
  IPAD_SAFARI_DESKTOP_UA,
  IPHONE_CHROME,
  IPHONE_SAFARI,
  fireBeforeInstallPrompt
} from './install-prompt.spec-helpers';
import { INSTALL_PROMPT_DISMISSED_KEY, INSTALL_PROMPT_HOST, InstallPromptService, isIosSafari } from './install-prompt.service';

function create(options: FakeHostOptions = {}): { service: InstallPromptService; host: FakeInstallHost } {
  const host = new FakeInstallHost(options);
  TestBed.configureTestingModule({ providers: [{ provide: INSTALL_PROMPT_HOST, useValue: host }] });
  return { service: TestBed.inject(InstallPromptService), host };
}

describe('InstallPromptService (issue #1387)', () => {
  describe('with a browser install prompt', () => {
    it('saves beforeinstallprompt without letting the browser show it, and prompts it only when asked', async () => {
      const { service, host } = create({ userAgent: ANDROID_CHROME });
      const event = fireBeforeInstallPrompt(host);

      expect(event.defaultPrevented).toBe(true);
      expect(event.promptCalls).toBe(0);
      expect(service.canPrompt).toBe(true);

      await service.requestInstall();

      expect(event.prompt).toHaveBeenCalledTimes(1);
      expect(service.helpKind).toBeNull();
    });

    it('clears the consumed event after an accepted prompt and forgets an earlier dismissal', async () => {
      const storage = new Map([[INSTALL_PROMPT_DISMISSED_KEY, 'true']]);
      const { service, host } = create({ storage });
      fireBeforeInstallPrompt(host, 'accepted');

      await service.requestInstall();

      expect(service.canPrompt).toBe(false);
      expect(storage.has(INSTALL_PROMPT_DISMISSED_KEY)).toBe(false);
      expect(service.isEntryAvailable).toBe(true);
    });

    it('remembers a dismissal under its one key, keeps the entry, and shows help on the next choice', async () => {
      const storage = new Map<string, string>();
      const { service, host } = create({ storage });
      const event = fireBeforeInstallPrompt(host, 'dismissed');

      await service.requestInstall();

      expect(storage.get(INSTALL_PROMPT_DISMISSED_KEY)).toBe('true');
      expect([...storage.keys()]).toEqual([INSTALL_PROMPT_DISMISSED_KEY]);
      expect(service.isEntryAvailable).toBe(true);
      expect(service.wasPromptDismissed).toBe(true);
      expect(service.canPrompt).toBe(false);

      await service.requestInstall();

      expect(event.prompt).toHaveBeenCalledTimes(1);
      expect(service.helpKind).toBe('browser');
    });

    it('uses a fresh event the browser fires after a dismissal', async () => {
      const { service, host } = create();
      const first = fireBeforeInstallPrompt(host, 'dismissed');
      await service.requestInstall();

      const fresh = fireBeforeInstallPrompt(host, 'accepted');
      await service.requestInstall();

      expect(first.prompt).toHaveBeenCalledTimes(1);
      expect(fresh.prompt).toHaveBeenCalledTimes(1);
    });

    it('survives storage that throws on a dismissal', async () => {
      const { service, host } = create({ storage: 'throws' });
      fireBeforeInstallPrompt(host, 'dismissed');

      await expect(service.requestInstall()).resolves.toBeUndefined();
      expect(service.wasPromptDismissed).toBe(false);
      expect(service.isEntryAvailable).toBe(true);
    });

    it('falls back to help when the browser refuses the prompt', async () => {
      const { service, host } = create();
      const event = fireBeforeInstallPrompt(host);
      (event.prompt as jest.Mock).mockRejectedValueOnce(new Error('already used'));

      await service.requestInstall();

      expect(service.helpKind).toBe('browser');
    });

    it('never prompts on its own', () => {
      const { host } = create();
      const event = fireBeforeInstallPrompt(host);

      expect(event.prompt).not.toHaveBeenCalled();
    });
  });

  describe('without a browser install prompt', () => {
    it.each([
      ['desktop Firefox', DESKTOP_FIREFOX, 0],
      ['Android Chrome before any event', ANDROID_CHROME, 5],
      ['Chrome on iPhone', IPHONE_CHROME, 5],
      ['a Mac without touch', IPAD_SAFARI_DESKTOP_UA, 0]
    ])('shows browser help on %s', async (_name, userAgent, maxTouchPoints) => {
      const { service } = create({ userAgent, maxTouchPoints });

      await service.requestInstall();

      expect(service.helpKind).toBe('browser');
    });

    it.each([
      ['iPhone Safari', IPHONE_SAFARI, 5],
      ['iPadOS Safari with a Mac user agent and touch', IPAD_SAFARI_DESKTOP_UA, 5]
    ])('shows the iOS steps on %s', async (_name, userAgent, maxTouchPoints) => {
      const { service } = create({ userAgent, maxTouchPoints });

      await service.requestInstall();

      expect(service.helpKind).toBe('ios');
      service.closeHelp();
      expect(service.helpKind).toBeNull();
    });
  });

  describe('when installed', () => {
    it('hides the entry in display-mode standalone', async () => {
      const { service, host } = create({ standaloneDisplay: true, userAgent: IPHONE_SAFARI });

      expect(service.isEntryAvailable).toBe(false);
      expect(host.mediaQueries).toContain('(display-mode: standalone)');
      await service.requestInstall();
      expect(service.helpKind).toBeNull();
    });

    it('hides the entry when iOS reports navigator.standalone', () => {
      const { service } = create({ userAgent: IPHONE_SAFARI, maxTouchPoints: 5, navigatorStandalone: true });

      expect(service.isEntryAvailable).toBe(false);
    });

    it('hides the entry, drops the saved prompt and closes help after appinstalled', async () => {
      const { service, host } = create();
      await service.requestInstall();
      fireBeforeInstallPrompt(host);

      host.dispatchEvent(new Event('appinstalled'));

      expect(service.isEntryAvailable).toBe(false);
      expect(service.canPrompt).toBe(false);
      expect(service.helpKind).toBeNull();
    });
  });

  it('stops listening when destroyed', () => {
    const { service, host } = create();
    service.ngOnDestroy();

    fireBeforeInstallPrompt(host);

    expect(service.canPrompt).toBe(false);
  });
});

describe('isIosSafari (issue #1387)', () => {
  it('treats a Mac user agent with touch support as iPadOS Safari', () => {
    expect(isIosSafari({ userAgent: IPAD_SAFARI_DESKTOP_UA, maxTouchPoints: 5 })).toBe(true);
    expect(isIosSafari({ userAgent: IPAD_SAFARI_DESKTOP_UA, maxTouchPoints: 0 })).toBe(false);
  });

  it('does not treat other iOS browsers or Android as iOS Safari', () => {
    expect(isIosSafari({ userAgent: IPHONE_SAFARI })).toBe(true);
    expect(isIosSafari({ userAgent: IPHONE_CHROME })).toBe(false);
    expect(isIosSafari({ userAgent: ANDROID_CHROME })).toBe(false);
  });
});
