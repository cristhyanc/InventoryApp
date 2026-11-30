import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { Observable, of, throwError } from 'rxjs';
import { AccessService, MemberAccessState } from '../../../access/access.service';
import { adminNavGroup, navLinks } from '../../../layout/navigation';
import { RolePreviewService } from '../../../role-preview/role-preview.service';
import { PlatformDiagnosticsAccessService } from '../../../services/platform-diagnostics-access.service';
import {
  SalesHistoryReminderService,
  SalesHistoryReminderState
} from '../../../services/sales-history-reminder.service';
import { ToastService } from '../../../services/toast.service';
import { SupportSessionService } from '../../../support-session/support-session.service';
import { SalesHistoryReminderAlertComponent } from './sales-history-reminder-alert.component';

interface Options {
  state?: Observable<SalesHistoryReminderState>;
  dismiss?: Observable<void>;
  allowed?: boolean;
  switchedOffKeys?: string[];
  sessionActive?: boolean;
  platformAdmin?: boolean;
  rolePreview?: boolean;
}

const ELIGIBLE: SalesHistoryReminderState = {
  shown: true,
  firstSalesImportAtUtc: null,
  firstSalesImportBy: null,
  dismissedAtUtc: null,
  dismissedBy: null
};

function accessState(switchedOffKeys: string[] | undefined): MemberAccessState {
  return {
    status: 'granted',
    access: {
      role: 'Owner',
      capabilities: new Set(['Imports.Run']),
      businessName: 'Fictional Vending',
      timeZoneId: 'Australia/Sydney',
      optionVisibility: switchedOffKeys === undefined ? undefined : { switchedOffKeys }
    }
  } as unknown as MemberAccessState;
}

async function render(options: Options = {}) {
  const read = jest.fn(() => options.state ?? of(ELIGIBLE));
  const dismiss = jest.fn(() => options.dismiss ?? of(undefined));
  const error = jest.fn();

  await TestBed.configureTestingModule({
    imports: [SalesHistoryReminderAlertComponent],
    providers: [
      provideRouter([]),
      { provide: SalesHistoryReminderService, useValue: { read, dismiss } },
      { provide: ToastService, useValue: { error } },
      {
        provide: AccessService,
        useValue: {
          allows: () => of(options.allowed ?? true),
          access$: of(accessState(options.switchedOffKeys ?? []))
        }
      },
      { provide: SupportSessionService, useValue: { active$: of(options.sessionActive ?? false) } },
      { provide: PlatformDiagnosticsAccessService, useValue: { granted$: of(options.platformAdmin ?? false) } },
      { provide: RolePreviewService, useValue: { active$: of(options.rolePreview ?? false) } }
    ]
  }).compileComponents();

  const fixture = TestBed.createComponent(SalesHistoryReminderAlertComponent);
  fixture.detectChanges();
  return { fixture, host: fixture.nativeElement as HTMLElement, read, dismiss, error };
}

function element(host: HTMLElement, testId: string): HTMLElement | null {
  return host.querySelector(`[data-testid="${testId}"]`);
}

describe('SalesHistoryReminderAlertComponent (issue #1354)', () => {
  afterEach(() => TestBed.resetTestingModule());

  it('shows the reminder with its two actions when the server and every client check allow it', async () => {
    const { host, fixture } = await render();

    expect(fixture.componentInstance.isShown).toBe(true);
    expect(element(host, 'sales-history-reminder-title')?.textContent?.trim()).toBe('Import your Nayax sales history');
    expect(element(host, 'sales-history-reminder-detail')?.textContent?.trim()).toBe(
      'Syncing only brings in recent sales; import your sales file from Nayax Core to add older ones.'
    );
    expect(element(host, 'sales-history-reminder-link')?.getAttribute('href')).toBe('/admin/imports');
    expect(element(host, 'sales-history-reminder-dismiss')?.textContent?.trim()).toBe("Don't remind me");
  });

  it('shows nothing when the server says it is not eligible', async () => {
    const { host, fixture } = await render({
      state: of({
        ...ELIGIBLE,
        shown: false,
        firstSalesImportAtUtc: '2026-11-20T01:00:00Z',
        firstSalesImportBy: { directoryTenantId: 'tenant-1', objectId: 'owner-1' }
      })
    });

    expect(fixture.componentInstance.isShown).toBe(false);
    expect(element(host, 'sales-history-reminder')).toBeNull();
  });

  it('asks nothing and shows nothing without Imports.Run', async () => {
    const { host, read } = await render({ allowed: false });

    expect(read).not.toHaveBeenCalled();
    expect(element(host, 'sales-history-reminder')).toBeNull();
  });

  it('asks nothing and shows nothing while the Imports destination is switched off', async () => {
    const { host, read } = await render({ switchedOffKeys: ['admin.imports'] });

    expect(read).not.toHaveBeenCalled();
    expect(element(host, 'sales-history-reminder')).toBeNull();
  });

  it('still shows for the platform administrator while Imports is switched off, as the menu still offers it', async () => {
    const { fixture, read } = await render({ switchedOffKeys: ['admin.imports'], platformAdmin: true });

    expect(read).toHaveBeenCalledTimes(1);
    expect(fixture.componentInstance.isShown).toBe(true);
  });

  it('hides for a platform administrator previewing a business role while Imports is switched off', async () => {
    const { host, read } = await render({ switchedOffKeys: ['admin.imports'], platformAdmin: true, rolePreview: true });

    expect(read).not.toHaveBeenCalled();
    expect(element(host, 'sales-history-reminder')).toBeNull();
  });

  it("reads its switch from the menu's own Imports declaration, which is admin.imports", () => {
    const imports = navLinks([adminNavGroup]).find((link) => link.route === '/admin/imports');

    expect(imports?.visibilityKey).toBe('admin.imports');
  });

  it('is not hidden by another destination being switched off', async () => {
    const { fixture } = await render({ switchedOffKeys: ['admin.historical-cost-recovery'] });

    expect(fixture.componentInstance.isShown).toBe(true);
  });

  it('asks nothing and shows nothing during a support session', async () => {
    const { host, read } = await render({ sessionActive: true });

    expect(read).not.toHaveBeenCalled();
    expect(element(host, 'sales-history-reminder')).toBeNull();
  });

  it('shows nothing when the read fails', async () => {
    const { host, fixture } = await render({ state: throwError(() => new Error('offline')) });

    expect(fixture.componentInstance.isShown).toBe(false);
    expect(element(host, 'sales-history-reminder')).toBeNull();
  });

  it("hides at once when Don't remind me succeeds", async () => {
    const { host, fixture, dismiss, error } = await render();

    (element(host, 'sales-history-reminder-dismiss') as HTMLButtonElement).click();
    fixture.detectChanges();

    expect(dismiss).toHaveBeenCalledTimes(1);
    expect(fixture.componentInstance.isShown).toBe(false);
    expect(element(host, 'sales-history-reminder')).toBeNull();
    expect(error).not.toHaveBeenCalled();
  });

  it("stays visible and shows an error toast when Don't remind me fails", async () => {
    const { host, fixture, error } = await render({ dismiss: throwError(() => new Error('refused')) });

    (element(host, 'sales-history-reminder-dismiss') as HTMLButtonElement).click();
    fixture.detectChanges();

    expect(fixture.componentInstance.isShown).toBe(true);
    expect(element(host, 'sales-history-reminder')).not.toBeNull();
    expect(error).toHaveBeenCalledWith('The reminder could not be dismissed. Try again.');
    expect((element(host, 'sales-history-reminder-dismiss') as HTMLButtonElement).disabled).toBe(false);
  });
});
