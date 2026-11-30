import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { Component } from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { FormsModule } from '@angular/forms';
import { Router, provideRouter } from '@angular/router';
import { ConnectionStub, stubNavigatorOnLine } from './connection-status.spec-helpers';
import { OFFLINE_BANNER_MESSAGE, OfflineBannerComponent } from './offline-banner.component';

/** A page with a draft the operator has typed but not saved, beside the banner. */
@Component({
  standalone: true,
  imports: [FormsModule, OfflineBannerComponent],
  template: `
    <app-offline-banner />
    <form>
      <input name="note" data-testid="draft" [(ngModel)]="draft" />
    </form>
  `
})
class DraftPageComponent {
  draft = '';
}

describe('OfflineBannerComponent (issue #1391)', () => {
  let connection: ConnectionStub;
  let fixture: ComponentFixture<DraftPageComponent>;
  let host: HTMLElement;

  async function render(initiallyOnline: boolean): Promise<void> {
    connection = stubNavigatorOnLine(initiallyOnline);
    await TestBed.configureTestingModule({
      imports: [DraftPageComponent],
      providers: [provideRouter([]), provideHttpClient(), provideHttpClientTesting()]
    }).compileComponents();
    fixture = TestBed.createComponent(DraftPageComponent);
    fixture.detectChanges();
    await fixture.whenStable();
    host = fixture.nativeElement as HTMLElement;
  }

  function banner(): HTMLElement | null {
    return host.querySelector<HTMLElement>('[data-testid="offline-banner"]');
  }

  function region(): HTMLElement {
    return host.querySelector<HTMLElement>('[data-testid="offline-banner-region"]')!;
  }

  function goOffline(): void {
    connection.goOffline();
    fixture.detectChanges();
  }

  function goOnline(): void {
    connection.goOnline();
    fixture.detectChanges();
  }

  afterEach(() => {
    TestBed.resetTestingModule();
    connection.restore();
    jest.restoreAllMocks();
  });

  it('shows the banner when the page loads offline', async () => {
    await render(false);

    expect(banner()?.textContent?.trim()).toBe(OFFLINE_BANNER_MESSAGE);
    expect(OFFLINE_BANNER_MESSAGE).toBe("You're offline. Reconnect to continue using Restockroo.");
  });

  it('shows nothing when the page loads online', async () => {
    await render(true);

    expect(banner()).toBeNull();
    expect(region().textContent?.trim()).toBe('');
  });

  it('appears on the offline event and disappears on the online event', async () => {
    await render(true);

    goOffline();
    expect(banner()).not.toBeNull();

    goOnline();
    expect(banner()).toBeNull();
  });

  it('says it in a polite live region that stays on the page, so the change itself is announced', async () => {
    await render(true);
    const before = region();

    expect(before.getAttribute('role')).toBe('status');
    expect(before.getAttribute('aria-live')).toBe('polite');
    expect(before.getAttribute('aria-atomic')).toBe('true');

    goOffline();
    expect(region()).toBe(before);
    expect(region().textContent?.trim()).toBe(OFFLINE_BANNER_MESSAGE);
  });

  it('is not modal and takes no focus', async () => {
    await render(true);
    const draft = host.querySelector<HTMLInputElement>('[data-testid="draft"]')!;
    draft.focus();

    goOffline();

    expect(host.querySelector('dialog, [aria-modal="true"], [role="alertdialog"]')).toBeNull();
    expect(banner()!.querySelector('button, a, input, [tabindex]')).toBeNull();
    expect(document.activeElement).toBe(draft);
  });

  it('keeps an unsaved draft through going offline and back online', async () => {
    await render(true);
    const draft = host.querySelector<HTMLInputElement>('[data-testid="draft"]')!;
    draft.value = 'Restock Monday';
    draft.dispatchEvent(new Event('input'));
    fixture.detectChanges();

    goOffline();
    goOnline();
    await fixture.whenStable();

    expect(fixture.componentInstance.draft).toBe('Restock Monday');
    expect(host.querySelector<HTMLInputElement>('[data-testid="draft"]')!.value).toBe('Restock Monday');
  });

  it('navigates nowhere, sends no request and shows no success message on reconnection', async () => {
    await render(false);
    const router = TestBed.inject(Router);
    const navigate = jest.spyOn(router, 'navigate');
    const navigateByUrl = jest.spyOn(router, 'navigateByUrl');
    const http = TestBed.inject(HttpTestingController);

    goOnline();
    goOffline();
    goOnline();

    expect(navigate).not.toHaveBeenCalled();
    expect(navigateByUrl).not.toHaveBeenCalled();
    http.verify();
    expect(region().textContent?.trim()).toBe('');
  });

  it('stops following the connection once it is destroyed', async () => {
    await render(true);
    const component = fixture.debugElement.children[0].componentInstance as OfflineBannerComponent;

    fixture.destroy();
    connection.goOffline();

    expect(component.offline).toBe(false);
  });
});
