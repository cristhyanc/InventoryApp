import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { Observable, of, throwError } from 'rxjs';
import { SiteCommissionAgreementsComponent } from './site-commission-agreements.component';
import { ReportingService, SiteCommissionAgreement } from '../../../services/reporting.service';
import { ToastService } from '../../../services/toast.service';
import { SiteListItem } from '../../../models/models';
import { SiteService } from '../../../services/site.service';
import { SupportSessionService } from '../../../support-session/support-session.service';
import { BusinessTimeZoneService } from '../../../formatting/business-time-zone.service';

function agreement(overrides: Partial<SiteCommissionAgreement> = {}): SiteCommissionAgreement {
  return { id: 1, siteId: 1, effectiveFrom: '2026-01-01', commissionRate: 0.1, frequency: 1, basis: 0, ...overrides };
}

/**
 * One row of the light site list this page's picker fills from (issue #841). The picker shows the
 * name only; `machineCount` is here to keep the fixture the shape the endpoint publishes.
 */
function site(overrides: Partial<SiteListItem> = {}): SiteListItem {
  return { siteId: 1, name: 'Main Office', machineCount: 3, ...overrides };
}

async function render(
  reporting: Partial<ReportingService>,
  siteService: Partial<SiteService> = { getList: jest.fn(() => of([site()])) },
  toast?: Partial<ToastService>,
  sessionActive: Observable<boolean> = of(false),
  timeZoneId?: string | null
) {
  await TestBed.configureTestingModule({
    imports: [SiteCommissionAgreementsComponent],
    providers: [
      provideRouter([]),
      { provide: ReportingService, useValue: reporting },
      { provide: SiteService, useValue: siteService },
      { provide: ToastService, useValue: { success: jest.fn(), error: jest.fn(), warning: jest.fn(), info: jest.fn(), ...toast } },
      { provide: SupportSessionService, useValue: { active$: sessionActive } }
    ]
  }).compileComponents();

  if (timeZoneId !== undefined) {
    TestBed.inject(BusinessTimeZoneService).publish(timeZoneId);
  }

  const fixture = TestBed.createComponent(SiteCommissionAgreementsComponent);
  fixture.detectChanges();
  return { fixture, host: fixture.nativeElement as HTMLElement };
}

describe('SiteCommissionAgreementsComponent (issue #388)', () => {
  it('loads the sites and current agreements on initialization', async () => {
    const siteCommissionAgreements = jest.fn(() => of([agreement()]));
    const { host } = await render({ siteCommissionAgreements, saveSiteCommissionAgreement: jest.fn() });

    expect(siteCommissionAgreements).toHaveBeenCalledTimes(1);
    expect(host.textContent).toContain('Main Office');
    // Shown as "10%" since issue #1422, beside "$0.20 per transaction" for the other type.
    expect(host.textContent).toContain('10%');
  });

  /**
   * Issue #841: the picker and the agreement table's site labels come from the light site list, and
   * the site summaries - 1 + M Nayax reads for figures this page never shows - are not asked for.
   */
  it('fills the site picker from the light site list and never from the site summaries', async () => {
    const siteService = { getList: jest.fn(() => of([site()])), getAll: jest.fn(() => of([])) };
    const { fixture, host } = await render(
      { siteCommissionAgreements: jest.fn(() => of([agreement()])), saveSiteCommissionAgreement: jest.fn() },
      siteService
    );

    expect(siteService.getList).toHaveBeenCalledTimes(1);
    expect(siteService.getAll).not.toHaveBeenCalled();
    expect(fixture.componentInstance.sites).toEqual([site()]);
    expect(Array.from(host.querySelectorAll('#commission-site option')).map((option) => option.textContent?.trim()))
      .toEqual(['Select a site', 'Main Office']);
  });

  it('labels an agreement whose site the list does not carry by its id', async () => {
    const { fixture } = await render(
      { siteCommissionAgreements: jest.fn(() => of([agreement({ siteId: 7 })])), saveSiteCommissionAgreement: jest.fn() }
    );

    expect(fixture.componentInstance.siteName(7)).toBe('Site 7');
  });

  it('shows an empty state and reports a toast error when loading agreements fails', async () => {
    const error = jest.fn();
    const { host } = await render(
      { siteCommissionAgreements: () => throwError(() => new Error('boom')), saveSiteCommissionAgreement: jest.fn() },
      undefined,
      { error }
    );

    expect(error).toHaveBeenCalledWith('Unable to load site commission agreements.');
    expect(host.textContent).toContain('No site commission agreements have been configured.');
  });

  it('rejects saving without a selected site without calling the API', async () => {
    const saveSiteCommissionAgreement = jest.fn();
    const error = jest.fn();
    const { fixture } = await render(
      { siteCommissionAgreements: jest.fn(() => of([])), saveSiteCommissionAgreement },
      undefined,
      { error }
    );

    fixture.componentInstance.commissionSiteId = null;
    fixture.componentInstance.saveCommissionAgreement();

    expect(saveSiteCommissionAgreement).not.toHaveBeenCalled();
    expect(error).toHaveBeenCalledWith('Enter a site, valid commission rate, and effective date.');
  });

  it('saves the agreement converting the percentage rate, shows a success toast, and reloads', async () => {
    const saveSiteCommissionAgreement = jest.fn(() => of(agreement()));
    const siteCommissionAgreements = jest.fn(() => of([]));
    const success = jest.fn();
    const { fixture } = await render(
      { siteCommissionAgreements, saveSiteCommissionAgreement },
      undefined,
      { success }
    );

    fixture.componentInstance.commissionSiteId = 1;
    fixture.componentInstance.commissionRate = 12.5;
    fixture.componentInstance.commissionEffectiveFrom = '2026-02-01';
    fixture.componentInstance.commissionFrequency = 1;
    fixture.componentInstance.commissionBasis = 0;
    fixture.componentInstance.commissionDueDays = 14;
    fixture.componentInstance.saveCommissionAgreement();

    expect(saveSiteCommissionAgreement).toHaveBeenCalledWith({
      siteId: 1, commissionRate: 0.125, effectiveFrom: '2026-02-01', frequency: 1, basis: 0, paymentDueDaysAfterPeriodEnd: 14
    });
    expect(success).toHaveBeenCalledWith('Site commission agreement saved.');
    expect(siteCommissionAgreements).toHaveBeenCalledTimes(2);
    expect(fixture.componentInstance.loading).toBe(false);
  });

  it('reports an API error on save failure without reloading', async () => {
    const siteCommissionAgreements = jest.fn(() => of([]));
    const saveSiteCommissionAgreement = jest.fn(() => throwError(() => ({ error: 'Overlapping agreement.' })));
    const error = jest.fn();
    const { fixture } = await render(
      { siteCommissionAgreements, saveSiteCommissionAgreement },
      undefined,
      { error }
    );

    fixture.componentInstance.commissionSiteId = 1;
    fixture.componentInstance.commissionRate = 10;
    fixture.componentInstance.commissionEffectiveFrom = '2026-02-01';
    fixture.componentInstance.saveCommissionAgreement();

    expect(error).toHaveBeenCalledWith('Overlapping agreement.');
    expect(siteCommissionAgreements).toHaveBeenCalledTimes(1);
    expect(fixture.componentInstance.loading).toBe(false);
  });
});

/**
 * Hiding the Save agreement write control and guarding its handler during a support session
 * (issue #659, extending #554). A session grants `SiteCommissionsManage`, so this control would
 * otherwise still render enabled.
 */
describe('SiteCommissionAgreementsComponent write control during a support session (issue #659)', () => {
  it('disables Save agreement while a session is active', async () => {
    const { host } = await render(
      { siteCommissionAgreements: jest.fn(() => of([])), saveSiteCommissionAgreement: jest.fn() },
      undefined,
      undefined,
      of(true)
    );

    const saveButton = host.querySelector('button.btn-primary') as HTMLButtonElement;
    expect(saveButton.disabled).toBe(true);
  });

  it('leaves Save agreement enabled while no session is active', async () => {
    const { host } = await render(
      { siteCommissionAgreements: jest.fn(() => of([])), saveSiteCommissionAgreement: jest.fn() },
      undefined,
      undefined,
      of(false)
    );

    const saveButton = host.querySelector('button.btn-primary') as HTMLButtonElement;
    expect(saveButton.disabled).toBe(false);
  });

  it('does not save while a session is active, even if the handler is invoked directly', async () => {
    const saveSiteCommissionAgreement = jest.fn();
    const { fixture } = await render(
      { siteCommissionAgreements: jest.fn(() => of([])), saveSiteCommissionAgreement },
      undefined,
      undefined,
      of(true)
    );

    fixture.componentInstance.commissionSiteId = 1;
    fixture.componentInstance.commissionRate = 10;
    fixture.componentInstance.commissionEffectiveFrom = '2026-02-01';
    fixture.componentInstance.saveCommissionAgreement();

    expect(saveSiteCommissionAgreement).not.toHaveBeenCalled();
  });

  /**
   * Issue #1254. The action is hidden during a session rather than disabled, the way Record Payment
   * was: there is no mid-edit state in a date picker nobody may submit. A session grants
   * `SiteCommissionsManage`, so the control would otherwise still render.
   */
  it('hides End agreement while a session is active', async () => {
    const { host } = await render(
      { siteCommissionAgreements: jest.fn(() => of([agreement()])), saveSiteCommissionAgreement: jest.fn() },
      undefined,
      undefined,
      of(true)
    );

    expect(host.querySelector('app-end-commission-agreement')).toBeNull();
    expect(host.textContent).not.toContain('End agreement');
  });

  it('does not end an agreement while a session is active, even if the handler is invoked directly', async () => {
    const endSiteCommissionAgreement = jest.fn();
    const { fixture } = await render(
      { siteCommissionAgreements: jest.fn(() => of([agreement()])), saveSiteCommissionAgreement: jest.fn(), endSiteCommissionAgreement },
      undefined,
      undefined,
      of(true)
    );

    fixture.componentInstance.endAgreement(agreement(), '2026-06-30');

    expect(endSiteCommissionAgreement).not.toHaveBeenCalled();
  });
});

/**
 * Ending an agreement from the current-agreements table (issue #1254), which is how a site's rate
 * changes: the add refuses any overlap, so an open-ended agreement blocked every later one for ever.
 */
describe('SiteCommissionAgreementsComponent End agreement (issue #1254)', () => {
  it('offers End agreement on every stored agreement while no session is active', async () => {
    const { host } = await render(
      { siteCommissionAgreements: jest.fn(() => of([agreement(), agreement({ id: 2, siteId: 1 })])), saveSiteCommissionAgreement: jest.fn() }
    );

    expect(host.querySelectorAll('app-end-commission-agreement')).toHaveLength(2);
    expect(host.textContent).toContain('End agreement');
  });

  it('ends the agreement, shows a success toast, and reloads', async () => {
    const siteCommissionAgreements = jest.fn(() => of([agreement()]));
    const endSiteCommissionAgreement = jest.fn(() => of(agreement({ effectiveTo: '2026-06-30' })));
    const success = jest.fn();
    const { fixture } = await render(
      { siteCommissionAgreements, saveSiteCommissionAgreement: jest.fn(), endSiteCommissionAgreement },
      undefined,
      { success }
    );

    fixture.componentInstance.endAgreement(agreement(), '2026-06-30');

    expect(endSiteCommissionAgreement).toHaveBeenCalledWith(1, '2026-06-30');
    expect(success).toHaveBeenCalledWith('Site commission agreement ended.');
    expect(siteCommissionAgreements).toHaveBeenCalledTimes(2);
    expect(fixture.componentInstance.loading).toBe(false);
  });

  it('reports the API refusal verbatim and does not reload', async () => {
    const siteCommissionAgreements = jest.fn(() => of([agreement()]));
    const endSiteCommissionAgreement = jest.fn(() =>
      throwError(() => ({ error: { message: "The end date must be on or after the agreement's start date." } }))
    );
    const error = jest.fn();
    const { fixture } = await render(
      { siteCommissionAgreements, saveSiteCommissionAgreement: jest.fn(), endSiteCommissionAgreement },
      undefined,
      { error }
    );

    fixture.componentInstance.endAgreement(agreement(), '2025-12-31');

    expect(error).toHaveBeenCalledWith("The end date must be on or after the agreement's start date.");
    expect(siteCommissionAgreements).toHaveBeenCalledTimes(1);
    expect(fixture.componentInstance.loading).toBe(false);
  });

  it('calls nothing for an agreement the listing carries no key for', async () => {
    const endSiteCommissionAgreement = jest.fn();
    const { fixture } = await render(
      { siteCommissionAgreements: jest.fn(() => of([])), saveSiteCommissionAgreement: jest.fn(), endSiteCommissionAgreement }
    );

    fixture.componentInstance.endAgreement(agreement({ id: undefined }), '2026-06-30');

    expect(endSiteCommissionAgreement).not.toHaveBeenCalled();
  });
});

/**
 * "Effective from" defaults to today's date in the business's own time zone, never the UTC date
 * (issue #1273).
 */
describe('SiteCommissionAgreementsComponent "Effective from" default date (issue #1273)', () => {
  afterEach(() => jest.useRealTimers());

  it("opens on the business's own calendar date at 08:30 Sydney, when UTC has not yet crossed into it", async () => {
    jest.useFakeTimers().setSystemTime(new Date('2026-11-12T21:30:00Z')); // 08:30 AEDT on 13 Nov

    const { fixture } = await render(
      { siteCommissionAgreements: jest.fn(() => of([])), saveSiteCommissionAgreement: jest.fn() },
      undefined,
      undefined,
      of(false),
      'Australia/Sydney'
    );

    expect(fixture.componentInstance.commissionEffectiveFrom).toBe('2026-11-13');
  });

  it("falls back to the browser's own local date, never the UTC date, while the time zone is still loading", async () => {
    const instant = new Date('2026-11-12T21:30:00Z');
    jest.useFakeTimers().setSystemTime(instant);

    const { fixture } = await render(
      { siteCommissionAgreements: jest.fn(() => of([])), saveSiteCommissionAgreement: jest.fn() }
    );

    const pad = (value: number) => value.toString().padStart(2, '0');
    const expected = `${instant.getFullYear()}-${pad(instant.getMonth() + 1)}-${pad(instant.getDate())}`;
    expect(fixture.componentInstance.commissionEffectiveFrom).toBe(expected);
  });
});

/**
 * Per-transaction and multi-party agreements on the add form and the list (issue #1422, over the API
 * of #1420 and #1421).
 */
describe('SiteCommissionAgreementsComponent per-transaction and Paid to (issue #1422)', () => {
  function select(host: HTMLElement, id: string, index: number) {
    const element = host.querySelector(`#${id}`) as HTMLSelectElement;
    element.selectedIndex = index;
    element.dispatchEvent(new Event('change'));
  }

  async function renderForm(overrides: Partial<ReportingService> = {}, toast?: Partial<ToastService>) {
    const saveSiteCommissionAgreement = jest.fn(() => of(agreement()));
    const siteCommissionAgreements = jest.fn(() => of([] as SiteCommissionAgreement[]));
    const rendered = await render({ siteCommissionAgreements, saveSiteCommissionAgreement, ...overrides }, undefined, toast);
    return { ...rendered, saveSiteCommissionAgreement, component: rendered.fixture.componentInstance };
  }

  it('defaults to Percentage of sales with the rate and basis, and a labelled optional Paid to', async () => {
    const { host } = await renderForm();

    expect((host.querySelector('#commission-type') as HTMLSelectElement).selectedOptions[0].textContent).toBe('Percentage of sales');
    expect(host.querySelector('#commission-rate')).not.toBeNull();
    expect(host.querySelector('#commission-basis')).not.toBeNull();
    expect(host.querySelector('#commission-amount')).toBeNull();
    const paidTo = host.querySelector('#commission-paid-to') as HTMLInputElement;
    expect(paidTo.placeholder).toBe('Site');
    expect(paidTo.getAttribute('maxlength')).toBe('100');
    expect(host.querySelector('label[for="commission-paid-to"]')?.textContent).toContain('Paid to');
  });

  it('hides the rate and basis and shows Amount per transaction when the type is switched', async () => {
    const { fixture, host } = await renderForm();

    select(host, 'commission-type', 1);
    fixture.detectChanges();

    expect(fixture.componentInstance.isPerTransactionForm).toBe(true);
    expect(host.querySelector('#commission-rate')).toBeNull();
    expect(host.querySelector('#commission-basis')).toBeNull();
    expect(host.querySelector('label[for="commission-amount"]')?.textContent).toBe('Amount per transaction ($)');
    expect(host.querySelector('#commission-paid-to')).not.toBeNull();
  });

  it.each([
    [0, 'The amount per transaction must be more than $0.00 and no more than $10.00.'],
    [-0.1, 'The amount per transaction must be more than $0.00 and no more than $10.00.'],
    [10.01, 'The amount per transaction must be more than $0.00 and no more than $10.00.'],
    [null, 'The amount per transaction must be more than $0.00 and no more than $10.00.'],
    [0.125, 'The amount per transaction can have at most two decimal places.'],
  ])('refuses an amount per transaction of %p before calling the API', async (amount, message) => {
    const error = jest.fn();
    const { component, saveSiteCommissionAgreement } = await renderForm({}, { error });
    component.commissionSiteId = 1;
    component.commissionType = 1;
    component.commissionAmountPerTransaction = amount;

    component.saveCommissionAgreement();

    expect(saveSiteCommissionAgreement).not.toHaveBeenCalled();
    expect(error).toHaveBeenCalledWith(message);
  });

  it('accepts $10.00 and $0.01, the two ends of the range', async () => {
    const { component, saveSiteCommissionAgreement } = await renderForm();
    component.commissionSiteId = 1;
    component.commissionType = 1;

    component.commissionAmountPerTransaction = 10;
    component.saveCommissionAgreement();
    component.commissionAmountPerTransaction = 0.01;
    component.saveCommissionAgreement();

    expect(saveSiteCommissionAgreement).toHaveBeenCalledTimes(2);
  });

  it('refuses a Paid to longer than 100 characters for either type, measured after trimming', async () => {
    const error = jest.fn();
    const { component, saveSiteCommissionAgreement } = await renderForm({}, { error });
    component.commissionSiteId = 1;
    component.commissionRate = 10;
    component.commissionPaidTo = 'x'.repeat(101);
    component.saveCommissionAgreement();
    component.commissionType = 1;
    component.commissionAmountPerTransaction = 0.1;
    component.saveCommissionAgreement();

    expect(error).toHaveBeenNthCalledWith(1, 'Paid to must be 100 characters or fewer.');
    expect(error).toHaveBeenNthCalledWith(2, 'Paid to must be 100 characters or fewer.');
    expect(saveSiteCommissionAgreement).not.toHaveBeenCalled();

    component.commissionPaidTo = `  ${'x'.repeat(100)}  `;
    component.saveCommissionAgreement();
    expect(saveSiteCommissionAgreement).toHaveBeenCalledWith(expect.objectContaining({ paidTo: 'x'.repeat(100) }));
  });

  it('refuses a per-transaction agreement without a site', async () => {
    const error = jest.fn();
    const { component, saveSiteCommissionAgreement } = await renderForm({}, { error });
    component.commissionSiteId = null;
    component.commissionType = 1;
    component.commissionAmountPerTransaction = 0.2;

    component.saveCommissionAgreement();

    expect(saveSiteCommissionAgreement).not.toHaveBeenCalled();
    expect(error).toHaveBeenCalledWith('Enter a site, a valid amount per transaction, and effective date.');
  });

  it('posts a per-transaction agreement with its type and amount and neither a rate nor a basis', async () => {
    const { component, saveSiteCommissionAgreement } = await renderForm();
    component.commissionSiteId = 1;
    component.commissionType = 1;
    component.commissionAmountPerTransaction = 0.2;
    component.commissionEffectiveFrom = '2026-12-01';
    component.commissionFrequency = 1;

    component.saveCommissionAgreement();

    expect(saveSiteCommissionAgreement).toHaveBeenCalledWith({
      siteId: 1, effectiveFrom: '2026-12-01', frequency: 1, paymentDueDaysAfterPeriodEnd: null,
      commissionType: 1, amountPerTransaction: 0.2
    });
  });

  it('posts a per-transaction agreement paid to a named party, trimmed', async () => {
    const { component, saveSiteCommissionAgreement } = await renderForm();
    component.commissionSiteId = 1;
    component.commissionType = 1;
    component.commissionAmountPerTransaction = 0.1;
    component.commissionEffectiveFrom = '2026-12-01';
    component.commissionPaidTo = '  JNV Vending ';

    component.saveCommissionAgreement();

    expect(saveSiteCommissionAgreement).toHaveBeenCalledWith({
      siteId: 1, effectiveFrom: '2026-12-01', frequency: 0, paymentDueDaysAfterPeriodEnd: null,
      commissionType: 1, amountPerTransaction: 0.1, paidTo: 'JNV Vending'
    });
  });

  it('posts a percentage agreement paid to a named party with its rate and basis', async () => {
    const { component, saveSiteCommissionAgreement } = await renderForm();
    component.commissionSiteId = 1;
    component.commissionRate = 5;
    component.commissionBasis = 1;
    component.commissionEffectiveFrom = '2026-12-01';
    component.commissionPaidTo = 'Centre management';

    component.saveCommissionAgreement();

    expect(saveSiteCommissionAgreement).toHaveBeenCalledWith({
      siteId: 1, effectiveFrom: '2026-12-01', frequency: 0, paymentDueDaysAfterPeriodEnd: null,
      commissionRate: 0.05, basis: 1, paidTo: 'Centre management'
    });
  });

  it("shows the server's refusal sentence for a same-party overlap (409)", async () => {
    const error = jest.fn();
    const conflict = { status: 409, error: { title: 'The request conflicts with the current state', detail: 'JNV Vending already has an agreement for this site covering these dates.', message: 'JNV Vending already has an agreement for this site covering these dates.' } };
    const { component } = await renderForm({ saveSiteCommissionAgreement: jest.fn(() => throwError(() => conflict)) }, { error });
    component.commissionSiteId = 1;
    component.commissionType = 1;
    component.commissionAmountPerTransaction = 0.1;
    component.commissionPaidTo = 'JNV Vending';

    component.saveCommissionAgreement();

    expect(error).toHaveBeenCalledWith('JNV Vending already has an agreement for this site covering these dates.');
  });

  it("shows the server's 400 detail sentence when it carries no message", async () => {
    const error = jest.fn();
    const refusal = { status: 400, error: { title: 'Request validation failed', detail: 'The amount per transaction can have at most two decimal places.' } };
    const { component } = await renderForm({ saveSiteCommissionAgreement: jest.fn(() => throwError(() => refusal)) }, { error });
    component.commissionSiteId = 1;
    component.commissionRate = 10;

    component.saveCommissionAgreement();

    expect(error).toHaveBeenCalledWith('The amount per transaction can have at most two decimal places.');
  });

  it('lists Paid to, the type, and the rate or amount for both types', async () => {
    const { host } = await render({
      siteCommissionAgreements: jest.fn(() => of([
        agreement({ id: 1, paidTo: '' }),
        agreement({ id: 2, paidTo: 'JNV Vending', commissionType: 1, commissionRate: null, basis: null, amountPerTransaction: 0.2 })
      ])),
      saveSiteCommissionAgreement: jest.fn()
    });

    const headers = Array.from(host.querySelectorAll('thead th')).map(cell => cell.textContent?.trim());
    expect(headers).toEqual(['Site', 'Paid to', 'Type', 'Effective', 'Rate or amount', 'Frequency', 'Basis', 'Due days', 'Actions']);
    const rows = Array.from(host.querySelectorAll('tbody tr')).map(tr => Array.from(tr.querySelectorAll('td')).slice(0, 8).map(td => td.textContent?.trim()));
    expect(rows[0]).toEqual(['Main Office', 'Site', 'Percentage of sales', '01/01/2026', '10%', 'Monthly', 'Gross Sales', '—']);
    expect(rows[1]).toEqual(['Main Office', 'JNV Vending', 'Fixed amount per transaction', '01/01/2026', '$0.20 per transaction', 'Monthly', '—', '—']);
    expect(host.querySelectorAll('app-end-commission-agreement')).toHaveLength(2);
  });

  it('ends a per-transaction agreement the same way as a percentage one', async () => {
    const perTransaction = agreement({ id: 9, commissionType: 1, commissionRate: null, basis: null, amountPerTransaction: 0.2, paidTo: 'JNV Vending' });
    const endSiteCommissionAgreement = jest.fn(() => of(perTransaction));
    const { fixture } = await render({ siteCommissionAgreements: jest.fn(() => of([perTransaction])), saveSiteCommissionAgreement: jest.fn(), endSiteCommissionAgreement });

    fixture.componentInstance.endAgreement(perTransaction, '2026-12-31');

    expect(endSiteCommissionAgreement).toHaveBeenCalledWith(9, '2026-12-31');
  });

  it('shows the agreements that will run together on the start date, and flags the same party', async () => {
    const stored = [
      agreement({ id: 1, siteId: 1, effectiveFrom: '2026-01-01T00:00:00', paidTo: '', commissionRate: 0.1 }),
      agreement({ id: 2, siteId: 1, effectiveFrom: '2026-01-01T00:00:00', paidTo: 'JNV Vending', commissionType: 1, commissionRate: null, basis: null, amountPerTransaction: 0.1 }),
      agreement({ id: 3, siteId: 1, effectiveFrom: '2025-01-01T00:00:00', effectiveTo: '2025-12-31T00:00:00', paidTo: 'Old landlord' }),
      agreement({ id: 4, siteId: 2, effectiveFrom: '2026-01-01T00:00:00', paidTo: 'Other site' })
    ];
    const { fixture, host } = await render({ siteCommissionAgreements: jest.fn(() => of(stored)), saveSiteCommissionAgreement: jest.fn() });
    const component = fixture.componentInstance;

    component.commissionSiteId = 1;
    component.commissionEffectiveFrom = '2026-06-01';
    component.commissionType = 1;
    component.commissionAmountPerTransaction = 0.2;
    component.commissionPaidTo = ' site ';
    fixture.detectChanges();

    const preview = host.querySelector('[data-testid="commission-run-together"]')!;
    const items = Array.from(preview.querySelectorAll('li')).map(li => li.textContent?.trim());
    expect(items).toHaveLength(3);
    expect(items[0]).toContain('Site: 10%');
    expect(items[0]).toContain('same party as this agreement');
    expect(items[1]).toBe('JNV Vending: $0.10 per transaction');
    expect(items[2]).toBe('Site: $0.20 per transaction (this agreement)');
    expect(preview.textContent).not.toContain('Old landlord');
    expect(preview.textContent).not.toContain('Other site');
  });

  it('shows no run-together notice when nothing covers the start date', async () => {
    const stored = [agreement({ id: 3, siteId: 1, effectiveFrom: '2025-01-01T00:00:00', effectiveTo: '2025-12-31T00:00:00' })];
    const { fixture, host } = await render({ siteCommissionAgreements: jest.fn(() => of(stored)), saveSiteCommissionAgreement: jest.fn() });
    fixture.componentInstance.commissionSiteId = 1;
    fixture.componentInstance.commissionEffectiveFrom = '2026-06-01';
    fixture.detectChanges();

    expect(host.querySelector('[data-testid="commission-run-together"]')).toBeNull();
  });

  it('explains per-transaction commission and several parties in the help text', async () => {
    const { host } = await renderForm();

    const help = host.querySelector('[data-testid="commission-help"]')!.textContent!;
    // SiteCommissionCalculator.ChargesTransaction charges only a completed sale above $0.00.
    expect(help).toContain('once for each completed card or cash sale worth more than $0.00');
    expect(help).toContain('Sales of $0.00 or less, refunds and cancelled sales do not count');
    expect(help).not.toContain('every completed sale');
    expect(help).toContain('Several parties can be paid at one site');
  });
});
