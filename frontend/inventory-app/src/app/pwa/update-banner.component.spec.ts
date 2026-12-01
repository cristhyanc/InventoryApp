import { HttpClient, provideHttpClient, withInterceptors } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { FakeSwUpdate, provideFakeUpdates } from './app-update.spec-helpers';
import { UPDATE_BANNER_MESSAGES, UpdateBannerComponent } from './update-banner.component';
import { writeActivityInterceptor } from './write-activity.interceptor';

describe('UpdateBannerComponent (issue #1388)', () => {
  let fixture: ComponentFixture<UpdateBannerComponent>;
  let host: HTMLElement;
  let sw: FakeSwUpdate;
  let reload: jest.Mock;
  let http: HttpClient;
  let backend: HttpTestingController;

  beforeEach(() => {
    sw = new FakeSwUpdate();
    reload = jest.fn();
    TestBed.configureTestingModule({
      imports: [UpdateBannerComponent],
      providers: [
        provideHttpClient(withInterceptors([writeActivityInterceptor])),
        provideHttpClientTesting(),
        ...provideFakeUpdates(sw, reload)
      ]
    });
    http = TestBed.inject(HttpClient);
    backend = TestBed.inject(HttpTestingController);
    fixture = TestBed.createComponent(UpdateBannerComponent);
    host = fixture.nativeElement as HTMLElement;
    fixture.detectChanges();
  });

  afterEach(() => backend.verify());

  const region = () => host.querySelector('[data-testid="update-banner-message"]') as HTMLElement;
  const button = () => host.querySelector('[data-testid="update-banner-reload"]') as HTMLButtonElement | null;
  const render = () => fixture.detectChanges();

  it('keeps an empty polite live region on the page and shows no button before an update', () => {
    expect(region()).not.toBeNull();
    expect(region().getAttribute('aria-live')).toBe('polite');
    expect(region().getAttribute('role')).toBe('status');
    expect(region().textContent?.trim()).toBe('');
    expect(button()).toBeNull();
  });

  it('shows the new-version sentence and a keyboard-reachable Reload button, and reloads only on its press', () => {
    sw.versionReady();
    render();

    expect(region().textContent).toContain(UPDATE_BANNER_MESSAGES.ready);
    const reloadButton = button()!;
    expect(reloadButton.tagName).toBe('BUTTON');
    expect(reloadButton.getAttribute('type')).toBe('button');
    expect(reloadButton.disabled).toBe(false);
    expect(reloadButton.textContent?.trim()).toBe('Reload');
    // A native, enabled button outside the live region: in the tab order and not re-announced.
    expect(reloadButton.tabIndex).toBe(0);
    expect(region().contains(reloadButton)).toBe(false);
    expect(reload).not.toHaveBeenCalled();

    reloadButton.click();
    expect(reload).toHaveBeenCalledTimes(1);
  });

  it('shows "Saving…" and disables Reload while a write is in flight', () => {
    sw.versionReady();
    http.post('/api/pick-list/refills', {}).subscribe();
    render();

    expect(region().textContent).toContain(UPDATE_BANNER_MESSAGES.saving);
    expect(button()!.disabled).toBe(true);
    button()!.click();
    expect(reload).not.toHaveBeenCalled();

    backend.expectOne('/api/pick-list/refills').flush({});
    render();
    expect(region().textContent).toContain(UPDATE_BANNER_MESSAGES.ready);
    expect(button()!.disabled).toBe(false);
  });

  it('after an uncertain write, the first press shows the check message and the second reloads', () => {
    sw.versionReady();
    http.post('/api/purchases', {}).subscribe({ error: () => undefined });
    backend.expectOne('/api/purchases').error(new ProgressEvent('error'));
    render();
    expect(region().textContent).not.toContain(UPDATE_BANNER_MESSAGES.checkLastChange);

    button()!.click();
    render();
    expect(reload).not.toHaveBeenCalled();
    expect(region().textContent).toContain(UPDATE_BANNER_MESSAGES.checkLastChange);
    expect(button()!.textContent?.trim()).toBe('Reload anyway');

    button()!.click();
    expect(reload).toHaveBeenCalledTimes(1);
  });

  it('on unrecoverable asks the person to reload, with the same button', () => {
    sw.broken();
    render();
    expect(region().textContent).toContain(UPDATE_BANNER_MESSAGES.unrecoverable);
    expect(reload).not.toHaveBeenCalled();
    button()!.click();
    expect(reload).toHaveBeenCalledTimes(1);
  });
});
