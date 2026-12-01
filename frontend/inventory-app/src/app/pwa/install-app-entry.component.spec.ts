import { Component, ViewChild } from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { UserMenuComponent } from '../layout/user-menu.component';
import { LandingHeaderComponent } from '../public/landing/landing-header.component';
import { InstallAppEntryComponent } from './install-app-entry.component';
import { InstallHelpDialogComponent } from './install-help-dialog.component';
import { INSTALL_PROMPT_DISMISSED_KEY, INSTALL_PROMPT_HOST } from './install-prompt.service';
import {
  ANDROID_CHROME,
  DESKTOP_FIREFOX,
  FakeHostOptions,
  FakeInstallHost,
  IPAD_SAFARI_DESKTOP_UA,
  IPHONE_SAFARI,
  fireBeforeInstallPrompt
} from './install-prompt.spec-helpers';

/**
 * Both places decision D3 puts the entry, composed the way the shell composes them: the landing
 * page header, and the signed-in user menu with the entry projected into it, plus the one help
 * dialog the shell renders outside both.
 */
@Component({
  standalone: true,
  imports: [LandingHeaderComponent, UserMenuComponent, InstallAppEntryComponent, InstallHelpDialogComponent],
  template: `
    <div data-testid="landing"><app-landing-header [isSignedIn]="false" /></div>
    <div data-testid="shell">
      <app-user-menu #userMenu [isSignedIn]="true" userName="Dana Owner">
        <app-install-app-entry placement="menu" />
      </app-user-menu>
    </div>
    <app-install-help-dialog />
  `
})
class ShellHostComponent {
  @ViewChild('userMenu') userMenu!: UserMenuComponent;
}

interface Rendered {
  fixture: ComponentFixture<ShellHostComponent>;
  host: FakeInstallHost;
  root: HTMLElement;
}

function render(options: FakeHostOptions = {}): Rendered {
  const host = new FakeInstallHost(options);
  TestBed.configureTestingModule({
    imports: [ShellHostComponent],
    providers: [provideRouter([]), { provide: INSTALL_PROMPT_HOST, useValue: host }]
  });
  const fixture = TestBed.createComponent(ShellHostComponent);
  fixture.detectChanges();
  return { fixture, host, root: fixture.nativeElement as HTMLElement };
}

function openUserMenu(rendered: Rendered): void {
  rendered.fixture.componentInstance.userMenu.toggle();
  rendered.fixture.detectChanges();
}

function entries(root: HTMLElement): { landingBar: HTMLButtonElement | null; landingMenu: HTMLButtonElement | null; menu: HTMLButtonElement | null } {
  return {
    landingBar: root.querySelector('[data-testid="install-entry-landing"]'),
    landingMenu: root.querySelector('[data-testid="install-entry-landing-menu"]'),
    menu: root.querySelector('[data-testid="install-entry-menu"]')
  };
}

function dialog(root: HTMLElement): HTMLDialogElement | null {
  return root.querySelector('[data-testid="install-help-dialog"]');
}

async function settle(fixture: ComponentFixture<unknown>): Promise<void> {
  await fixture.whenStable();
  fixture.detectChanges();
}

describe('Install Restockroo entry (issue #1387)', () => {
  it('is offered on the landing page and in the user menu as a button named "Install Restockroo"', () => {
    const rendered = render();
    openUserMenu(rendered);

    const { landingBar, landingMenu, menu } = entries(rendered.root);
    for (const entry of [landingBar, landingMenu, menu]) {
      expect(entry).not.toBeNull();
      expect(entry?.tagName).toBe('BUTTON');
      expect(entry?.getAttribute('type')).toBe('button');
      expect(entry?.textContent?.trim()).toBe('Install Restockroo');
    }
    expect(dialog(rendered.root)).toBeNull();
  });

  it('calls prompt() on the saved event when chosen from either location', async () => {
    const rendered = render({ userAgent: ANDROID_CHROME });
    const landingEvent = fireBeforeInstallPrompt(rendered.host);

    entries(rendered.root).landingBar?.click();
    await settle(rendered.fixture);
    expect(landingEvent.prompt).toHaveBeenCalledTimes(1);

    const menuEvent = fireBeforeInstallPrompt(rendered.host);
    openUserMenu(rendered);
    entries(rendered.root).menu?.click();
    await settle(rendered.fixture);

    expect(menuEvent.prompt).toHaveBeenCalledTimes(1);
    expect(dialog(rendered.root)).toBeNull();
  });

  it('shows help instead of a prompt when the browser never fired beforeinstallprompt', async () => {
    const rendered = render({ userAgent: DESKTOP_FIREFOX });

    entries(rendered.root).landingMenu?.click();
    await settle(rendered.fixture);

    const panel = dialog(rendered.root);
    expect(panel?.open).toBe(true);
    expect(panel?.getAttribute('aria-labelledby')).toBeTruthy();
    expect(panel?.textContent).toContain('Install Restockroo');
    expect(panel?.querySelector('[data-testid="install-help-browser"]')).not.toBeNull();
    expect(panel?.querySelector('[data-testid="install-help-ios"]')).toBeNull();
    expect(panel?.querySelector('[data-testid="install-help-dismissed-note"]')).toBeNull();
  });

  it('mentions an earlier dismissal in the help but still offers the entry', async () => {
    const rendered = render({ storage: new Map([[INSTALL_PROMPT_DISMISSED_KEY, 'true']]) });

    expect(entries(rendered.root).landingBar).not.toBeNull();
    entries(rendered.root).landingBar?.click();
    await settle(rendered.fixture);

    expect(dialog(rendered.root)?.querySelector('[data-testid="install-help-dismissed-note"]')).not.toBeNull();
  });

  it.each([
    ['iPhone Safari', IPHONE_SAFARI],
    ['iPadOS Safari reporting a Mac user agent', IPAD_SAFARI_DESKTOP_UA]
  ])('opens the Share, Add to Home Screen, Open as Web App steps on %s', async (_name, userAgent) => {
    const rendered = render({ userAgent, maxTouchPoints: 5 });
    openUserMenu(rendered);

    entries(rendered.root).menu?.click();
    await settle(rendered.fixture);

    const steps = dialog(rendered.root)?.querySelector('[data-testid="install-help-ios"]');
    const text = steps?.textContent ?? '';
    expect(steps?.tagName).toBe('OL');
    expect(text.indexOf('Share')).toBeGreaterThan(-1);
    expect(text.indexOf('Add to Home Screen')).toBeGreaterThan(text.indexOf('Share'));
    expect(text).toContain('Open as Web App');
  });

  it('focuses Done in the help, closes on it, and leaves the user menu open behind the dialog', async () => {
    const rendered = render();
    openUserMenu(rendered);
    entries(rendered.root).menu?.click();
    await settle(rendered.fixture);

    const done = Array.from(dialog(rendered.root)?.querySelectorAll('button') ?? []).find((b) => b.textContent?.trim() === 'Done');
    expect(document.activeElement).toBe(done);

    done?.click();
    await settle(rendered.fixture);

    expect(dialog(rendered.root)).toBeNull();
    expect(entries(rendered.root).menu).not.toBeNull();
  });

  it('closes the help on Escape without also closing the user menu', async () => {
    const rendered = render();
    openUserMenu(rendered);
    entries(rendered.root).menu?.click();
    await settle(rendered.fixture);

    dialog(rendered.root)?.dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape', bubbles: true, cancelable: true }));
    await settle(rendered.fixture);

    expect(dialog(rendered.root)).toBeNull();
    expect(rendered.fixture.componentInstance.userMenu.isOpen).toBe(true);
  });

  it('is hidden in both locations in display-mode standalone', () => {
    const rendered = render({ standaloneDisplay: true });
    openUserMenu(rendered);

    expect(entries(rendered.root)).toEqual({ landingBar: null, landingMenu: null, menu: null });
  });

  it('is hidden in both locations when iOS reports navigator.standalone', () => {
    const rendered = render({ userAgent: IPHONE_SAFARI, maxTouchPoints: 5, navigatorStandalone: true });
    openUserMenu(rendered);

    expect(entries(rendered.root)).toEqual({ landingBar: null, landingMenu: null, menu: null });
  });

  it('disappears from both locations after appinstalled', () => {
    const rendered = render();
    openUserMenu(rendered);
    expect(entries(rendered.root).menu).not.toBeNull();

    rendered.host.dispatchEvent(new Event('appinstalled'));
    rendered.fixture.detectChanges();

    expect(entries(rendered.root)).toEqual({ landingBar: null, landingMenu: null, menu: null });
  });
});
