import { ComponentFixture, TestBed } from '@angular/core/testing';
import { of } from 'rxjs';
import { SiteCommissionsReportComponent } from './site-commissions-report.component';
import {
  ReportingService, SiteCommissionParty, SiteCommissionReport, SiteCommissionRow, SiteCommissionTermSegment
} from '../../services/reporting.service';
import { SiteService } from '../../services/site.service';
import { BusinessTimeZoneService } from '../../formatting/business-time-zone.service';
import { provideNayaxConnectionStatus } from '../../provider/provider-availability.spec-helpers';

function row(overrides: Partial<SiteCommissionRow> = {}): SiteCommissionRow {
  return {
    siteId: 1,
    siteName: 'Main Office',
    periodStart: '2026-01-01',
    periodEnd: '2026-01-31',
    frequency: 'Monthly',
    basis: 'Gross Sales',
    grossSales: 1000,
    cardSales: 800,
    cashSales: 200,
    eligibleSales: 1000,
    commissionRate: 0.1,
    commissionDue: 100,
    machines: [{ machineId: 7, machineName: 'Machine 7', transactionCount: 4, grossSales: 1000, cardSales: 800, cashSales: 200, eligibleSales: 1000, commissionDue: 100 }],
    products: [{ productName: 'Water', totalVends: 4, totalSales: 1000 }],
    ...overrides
  };
}

function report(rows: SiteCommissionRow[] = [row()]): SiteCommissionReport {
  return { from: '2026-01-01', to: '2026-01-31', rows };
}

/**
 * `SupportSessionService` is deliberately **not** provided here, and `ReportingService` is a stub
 * that answers the report and nothing else: the page makes no write call, so every test below would
 * fail to construct the component if one came back. `siteCommissionAgreements` is still stubbed only
 * so the tests can prove the page never calls it (issue #1443): the report's own term segments name
 * each of a party's amounts, so the stored agreements are not read here at all.
 */
async function render(
  timeZoneId?: string | null,
  answer: SiteCommissionReport = report()
) {
  const reporting = {
    siteCommissions: jest.fn(() => of(answer)),
    siteCommissionAgreements: jest.fn(() => of([]))
  };

  await TestBed.configureTestingModule({
    imports: [SiteCommissionsReportComponent],
    providers: [
      { provide: ReportingService, useValue: reporting },
      { provide: SiteService, useValue: { getList: jest.fn(() => of([])) } },
      provideNayaxConnectionStatus()
    ]
  }).compileComponents();

  if (timeZoneId !== undefined) {
    TestBed.inject(BusinessTimeZoneService).publish(timeZoneId);
  }

  const fixture = TestBed.createComponent(SiteCommissionsReportComponent);
  fixture.detectChanges();
  return { fixture, component: fixture.componentInstance, host: fixture.nativeElement as HTMLElement, reporting };
}

afterEach(() => TestBed.resetTestingModule());

/**
 * The page reports commission due and nothing about payment (issue #1251, the repository owner's
 * decision of 13 November 2026). A recorded payment only ever counted for the exact period it was
 * recorded against, so Paid, Outstanding and Status showed paid commission as owing for any other
 * range - and Record Payment accepted a second payment for the same sales. The whole of that is
 * gone from this screen, and the figures it never derived from a payment are untouched.
 */
describe('SiteCommissionsReportComponent without payment recording (issue #1251)', () => {
  function selectRow(fixture: ComponentFixture<SiteCommissionsReportComponent>) {
    fixture.componentInstance.selected = row();
    fixture.detectChanges();
  }

  it('shows no Paid, Outstanding or Status column in the table', async () => {
    const { host } = await render();

    const headers = Array.from(host.querySelectorAll('th')).map((cell) => cell.textContent?.trim());
    expect(headers).not.toContain('Paid');
    expect(headers).not.toContain('Outstanding');
    expect(headers).not.toContain('Status');
  });

  it('still shows the site, its rate and the commission due', async () => {
    const { host } = await render();

    const headers = Array.from(host.querySelectorAll('th')).map((cell) => cell.textContent?.trim());
    expect(headers).toContain('Due');
    expect(headers).toContain('Eligible Sales');
    const cells = Array.from(host.querySelectorAll('tbody td')).map((cell) => cell.textContent?.trim());
    expect(cells).toContain('Main Office');
    expect(cells).toContain('$100.00');
    expect(cells).toContain('10.00%');
  });

  it('shows no Outstanding figure, no Payment history and no Record Payment control in the details', async () => {
    const { fixture, host } = await render();
    selectRow(fixture);

    expect(host.textContent).not.toContain('Outstanding');
    expect(host.textContent).not.toContain('Payment history');
    expect(Array.from(host.querySelectorAll('button')).map((button) => button.textContent?.trim()))
      .not.toContain('Record Payment');
  });

  it('keeps the machine breakdown and the products sold in the details', async () => {
    const { fixture, host } = await render();
    selectRow(fixture);

    expect(host.textContent).toContain('Machine breakdown');
    expect(host.textContent).toContain('Machine 7');
    expect(host.textContent).toContain('Products sold');
    expect(host.textContent).toContain('Water');
  });

  /**
   * The printable page is the same answer on paper, so it drops the same two sections and keeps the
   * rest. `window.open` is replaced with a document that records what was written to it.
   */
  it('prints the details without Outstanding or Payment history', async () => {
    const { fixture, component } = await render();
    selectRow(fixture);
    let printed = '';
    const popup = {
      document: { write: (html: string) => (printed += html), close: () => undefined },
      focus: () => undefined,
      print: () => undefined,
    };
    const open = jest.spyOn(window, 'open').mockReturnValue(popup as unknown as Window);

    component.printDetails();
    open.mockRestore();

    expect(printed).toContain('Commission Due');
    expect(printed).toContain('Machine breakdown');
    expect(printed).toContain('Products sold');
    expect(printed).not.toContain('Outstanding');
    expect(printed).not.toContain('Payment history');
  });
});

/**
 * The period presets read "today" from the business's own time zone, never the UTC date (issue
 * #1273).
 */
describe('SiteCommissionsReportComponent period presets read the business time zone (issue #1273)', () => {
  afterEach(() => jest.useRealTimers());

  it('defaults This month to the Sydney date at construction, when UTC has not yet crossed into it', async () => {
    jest.useFakeTimers().setSystemTime(new Date('2026-11-12T21:30:00Z')); // 08:30 AEDT on 13 Nov
    const { component } = await render('Australia/Sydney');

    expect(component.period).toBe('thisMonth');
    expect(component.from).toBe('2026-11-01');
    expect(component.to).toBe('2026-11-13');
  });

  it('gives the Sydney month for This month and Last month on the last day of the month, while UTC is still the day before', async () => {
    jest.useFakeTimers().setSystemTime(new Date('2026-11-29T21:30:00Z')); // 08:30 AEDT on 30 Nov
    const { component } = await render('Australia/Sydney');

    component.selectPeriod('thisMonth');
    expect(component.from).toBe('2026-11-01');
    expect(component.to).toBe('2026-11-30');

    component.selectPeriod('lastMonth');
    expect(component.from).toBe('2026-10-01');
    expect(component.to).toBe('2026-10-31');
  });

  it('starts Current FY on 1 July of the new year and ends Previous FY on 30 June, at 08:30 Sydney on 1 July while UTC is still 30 June', async () => {
    jest.useFakeTimers().setSystemTime(new Date('2026-06-30T22:30:00Z')); // 08:30 AEST on 1 July
    const { component } = await render('Australia/Sydney');

    component.selectPeriod('currentFy');
    expect(component.from).toBe('2026-07-01');
    expect(component.to).toBe('2026-07-01');

    component.selectPeriod('previousFy');
    expect(component.from).toBe('2025-07-01');
    expect(component.to).toBe('2026-06-30');
  });

  it('keeps Current FY in the old financial year at 23:30 Sydney on 30 June', async () => {
    jest.useFakeTimers().setSystemTime(new Date('2026-06-30T13:30:00Z')); // 23:30 AEST on 30 June
    const { component } = await render('Australia/Sydney');

    component.selectPeriod('currentFy');
    expect(component.from).toBe('2025-07-01');
    expect(component.to).toBe('2026-06-30');
  });

  it('falls back to the device local date, never the UTC date, while the time zone is not known yet', async () => {
    jest.useFakeTimers().setSystemTime(new Date(2026, 10, 13, 8, 30)); // local 13 Nov 2026 08:30
    const { component } = await render(null);

    expect(component.from).toBe('2026-11-01');
    expect(component.to).toBe('2026-11-13');
  });
});

function party(overrides: Partial<SiteCommissionParty> = {}): SiteCommissionParty {
  return {
    paidTo: 'Site', commissionType: 0, commissionRate: 0.1, basis: 0, amountPerTransaction: null,
    eligibleSales: 1000, chargedTransactionCount: 0, commissionDue: 100, ...overrides
  };
}

/** One set of terms a party was charged on, over every stretch of the period it covered (issue #1443). */
function segment(overrides: Partial<SiteCommissionTermSegment> = {}): SiteCommissionTermSegment {
  return {
    commissionType: 0, commissionRate: 0.1, basis: 0, amountPerTransaction: null,
    ranges: [{ from: '2026-01-01T00:00:00', to: '2026-01-31T00:00:00' }],
    eligibleSales: 1000, chargedTransactionCount: 0, commissionDue: 100, ...overrides
  };
}

/**
 * A Rebel-style site: the site paid $0.20 and JNV Vending $0.10 for each of 40 completed sales worth
 * $160.00 - the API counts a charged sale's value as a per-transaction party's eligible sales.
 */
function rebelRow(overrides: Partial<SiteCommissionRow> = {}): SiteCommissionRow {
  return row({
    siteId: 2, siteName: 'Rebel', commissionType: 1, commissionRate: null, amountPerTransaction: 0.2,
    commissionDue: 12, chargedTransactionCount: 40,
    parties: [
      party({
        paidTo: 'Site', commissionType: 1, commissionRate: null, basis: null, amountPerTransaction: 0.2,
        eligibleSales: 160, chargedTransactionCount: 40, commissionDue: 8,
        segments: [segment({ commissionType: 1, commissionRate: null, basis: null, amountPerTransaction: 0.2, eligibleSales: 160, chargedTransactionCount: 40, commissionDue: 8 })]
      }),
      party({
        paidTo: 'JNV Vending', commissionType: 1, commissionRate: null, basis: null, amountPerTransaction: 0.1,
        eligibleSales: 160, chargedTransactionCount: 40, commissionDue: 4,
        segments: [segment({ commissionType: 1, commissionRate: null, basis: null, amountPerTransaction: 0.1, eligibleSales: 160, chargedTransactionCount: 40, commissionDue: 4 })]
      })
    ],
    ...overrides
  });
}

/**
 * The text of each cell, without the copy of a party's transactions or eligible sales that only a
 * phone-width screen shows under its rate (its own column is hidden there).
 */
function cellsOf(element: Element): string[] {
  const copy = element.cloneNode(true) as Element;
  copy.querySelectorAll('.sm\\:hidden').forEach(node => node.remove());
  return Array.from(copy.querySelectorAll('td')).map(cell => cell.textContent?.trim() ?? '');
}

/** The per-party breakdown of a site's commission (issue #1422, over the API of #1420 and #1421). */
describe('SiteCommissionsReportComponent per-party breakdown (issue #1422)', () => {
  it('shows a site with one percentage agreement as before, with only its Paid to label added', async () => {
    const { host } = await render(undefined, report([row({ parties: [party()] })]));

    const headers = Array.from(host.querySelectorAll('thead th')).map(cell => cell.textContent?.trim());
    expect(headers).toEqual(['Site', 'Paid to', 'Frequency', 'Basis', 'Eligible Sales', 'Rate', 'Due', 'Details']);
    const rows = host.querySelectorAll('tbody tr');
    expect(rows).toHaveLength(1);
    expect(cellsOf(rows[0])).toEqual(['Main Office', 'Site', 'Monthly', 'Gross Sales', '$1,000.00', '10.00%', '$100.00', 'Details']);
  });

  it('lists every party of a Rebel-style site under its site total', async () => {
    const { host } = await render(undefined, report([rebelRow()]));

    const total = host.querySelector('[data-testid="commission-site-total"]')!;
    expect(cellsOf(total)).toEqual(['Rebel', '2 parties', 'Monthly', '—', '—', 'Several agreements', '$12.00 site total', 'Details']);
    const parties = Array.from(host.querySelectorAll('[data-testid="commission-party-row"]')).map(cellsOf);
    expect(parties).toEqual([
      ['Rebel,', 'Site', '', '—', '40 transactions', '$0.20 per transaction', '$8.00', ''],
      ['Rebel,', 'JNV Vending', '', '—', '40 transactions', '$0.10 per transaction', '$4.00', '']
    ]);
  });

  it('breaks down a site paid a percentage and a per-transaction agreement together', async () => {
    const mixed = row({
      commissionDue: 104,
      parties: [
        party({ paidTo: 'Site', commissionDue: 100 }),
        party({ paidTo: 'JNV Vending', commissionType: 1, commissionRate: null, basis: null, amountPerTransaction: 0.1, eligibleSales: 160, chargedTransactionCount: 40, commissionDue: 4 })
      ]
    });
    const { fixture, host } = await render(undefined, report([mixed]));

    const parties = Array.from(host.querySelectorAll('[data-testid="commission-party-row"]')).map(cellsOf);
    expect(parties[0]).toEqual(['Main Office,', 'Site', '', 'Gross Sales', '$1,000.00', '10.00%', '$100.00', '']);
    expect(parties[1]).toEqual(['Main Office,', 'JNV Vending', '', '—', '40 transactions', '$0.10 per transaction', '$4.00', '']);

    fixture.componentInstance.selected = mixed;
    fixture.detectChanges();
    const breakdown = host.querySelector('[data-testid="commission-party-breakdown"]')!;
    expect(Array.from(breakdown.querySelectorAll('tbody tr')).map(cellsOf)).toEqual([
      ['Site', '10.00%', '$1,000.00', '$100.00'],
      ['JNV Vending', '$0.10 per transaction', '40 transactions', '$4.00'],
      ['Site total', '', '', '$104.00']
    ]);
  });

  /**
   * A party whose own amount changed during the period: the API reports one total and no single
   * amount, and **one term segment per amount** (issue #1443), so the page shows each amount, the
   * dates it covered and its own commission from the report itself. Realistic API figures: 20 sales
   * at $0.10 ($2.00) and 20 at $0.20 ($4.00), worth $160.00 in all, give 40 charged transactions,
   * $160.00 eligible sales and $6.00 due - and the 40 must not be lost.
   */
  const changedSegments = () => [
    segment({ commissionType: 1, commissionRate: null, basis: null, amountPerTransaction: 0.1, ranges: [{ from: '2026-01-01T00:00:00', to: '2026-01-15T00:00:00' }], eligibleSales: 80, chargedTransactionCount: 20, commissionDue: 2 }),
    segment({ commissionType: 1, commissionRate: null, basis: null, amountPerTransaction: 0.2, ranges: [{ from: '2026-01-16T00:00:00', to: '2026-01-31T00:00:00' }], eligibleSales: 80, chargedTransactionCount: 20, commissionDue: 4 })
  ];
  const changedParty = () => party({ paidTo: 'JNV Vending', commissionType: null, commissionRate: null, basis: null, amountPerTransaction: null, eligibleSales: 160, chargedTransactionCount: 40, commissionDue: 6, segments: changedSegments() });
  const changedRow = () => rebelRow({
    parties: [
      party({
        paidTo: 'Site', commissionType: 1, commissionRate: null, basis: null, amountPerTransaction: 0.2,
        eligibleSales: 160, chargedTransactionCount: 40, commissionDue: 8,
        segments: [segment({ commissionType: 1, commissionRate: null, basis: null, amountPerTransaction: 0.2, eligibleSales: 160, chargedTransactionCount: 40, commissionDue: 8 })]
      }),
      changedParty()
    ],
    commissionDue: 14
  });
  const firstSegmentLine = '$0.10 per transaction from 01/01/2026 to 15/01/2026 · $2.00';
  const secondSegmentLine = '$0.20 per transaction from 16/01/2026 to 31/01/2026 · $4.00';
  const changedMeasure = '40 transactions charged · $160.00 eligible sales';

  it('lists each amount of a party whose amount changed during the period with its own commission', async () => {
    const changed = changedRow();
    const { fixture, host } = await render(undefined, report([changed]));
    fixture.componentInstance.selected = changed;
    fixture.detectChanges();

    const breakdown = host.querySelector('[data-testid="commission-party-breakdown"]')!;
    const jnv = cellsOf(breakdown.querySelectorAll('tbody tr')[1]);
    expect(jnv[0]).toBe('JNV Vending');
    expect(jnv[1]).toContain('Changed during the period');
    expect(jnv[1]).toContain(firstSegmentLine);
    expect(jnv[1]).toContain(secondSegmentLine);
    // The party's own total stays the authoritative figure, and it is the sum of the two amounts.
    expect(jnv[3]).toBe('$6.00');
  });

  it('lists each amount with its own commission in the summary table too', async () => {
    const { host } = await render(undefined, report([changedRow()]));

    const jnv = Array.from(host.querySelectorAll('[data-testid="commission-party-row"]')).map(cellsOf)[1];
    expect(jnv[5]).toContain('Changed during the period');
    expect(jnv[5]).toContain(firstSegmentLine);
    expect(jnv[5]).toContain(secondSegmentLine);
    expect(jnv[6]).toBe('$6.00');
  });

  it('prints each amount of a changed party with its own commission', async () => {
    const changed = changedRow();
    const { fixture, component } = await render(undefined, report([changed]));
    component.selected = changed;
    fixture.detectChanges();
    let printed = '';
    const popup = { document: { write: (html: string) => (printed += html), close: () => undefined }, focus: () => undefined, print: () => undefined };
    const open = jest.spyOn(window, 'open').mockReturnValue(popup as unknown as Window);

    component.printDetails();
    open.mockRestore();

    expect(printed).toContain('Changed during the period');
    expect(printed).toContain(firstSegmentLine);
    expect(printed).toContain(secondSegmentLine);
  });

  it('never reads the stored agreements, not even for a party whose amount changed', async () => {
    const { reporting } = await render(undefined, report([changedRow()]));

    expect(reporting.siteCommissionAgreements).not.toHaveBeenCalled();
  });

  it('keeps the 40 charged transactions of a party whose amount changed in the summary, details, phone width and print', async () => {
    const changed = changedRow();
    const { fixture, host, component } = await render(undefined, report([changed]));

    const summary = Array.from(host.querySelectorAll('[data-testid="commission-party-row"]')).map(cellsOf)[1];
    expect(summary[1]).toBe('JNV Vending');
    expect(summary[4]).toBe(changedMeasure);
    expect(summary[6]).toBe('$6.00');

    component.selected = changed;
    fixture.detectChanges();
    const breakdown = host.querySelector('[data-testid="commission-party-breakdown"]')!;
    expect(cellsOf(breakdown.querySelectorAll('tbody tr')[1])[2]).toBe(changedMeasure);
    expect(breakdown.querySelectorAll('tbody tr')[1].querySelector('.sm\\:hidden')?.textContent?.trim()).toBe(changedMeasure);

    let printed = '';
    const popup = { document: { write: (html: string) => (printed += html), close: () => undefined }, focus: () => undefined, print: () => undefined };
    const open = jest.spyOn(window, 'open').mockReturnValue(popup as unknown as Window);
    component.printDetails();
    open.mockRestore();
    expect(printed).toContain(`<td>${changedMeasure}</td><td>$6.00</td>`);
  });

  it('shows both labelled measures and both sets of terms for a party that moved from a percentage to a fixed amount', async () => {
    // 10% of $100.00 eligible sales, then $0.20 on 20 charged sales worth $80.00: $14.00 in all.
    const mixed = row({
      commissionDue: 14,
      parties: [party({
        paidTo: 'Site', commissionType: null, commissionRate: null, basis: null, amountPerTransaction: null,
        eligibleSales: 180, chargedTransactionCount: 20, commissionDue: 14,
        segments: [
          segment({ commissionType: 0, commissionRate: 0.1, basis: 0, ranges: [{ from: '2026-01-01T00:00:00', to: '2026-01-15T00:00:00' }], eligibleSales: 100, chargedTransactionCount: 0, commissionDue: 10 }),
          segment({ commissionType: 1, commissionRate: null, basis: null, amountPerTransaction: 0.2, ranges: [{ from: '2026-01-16T00:00:00', to: '2026-01-31T00:00:00' }], eligibleSales: 80, chargedTransactionCount: 20, commissionDue: 4 })
        ]
      })]
    });
    const { host } = await render(undefined, report([mixed]));

    const cells = cellsOf(host.querySelector('tbody tr')!);
    expect(cells[4]).toBe('20 transactions charged · $180.00 eligible sales');
    expect(cells[5]).toContain('Changed during the period');
    expect(cells[5]).toContain('10.00% from 01/01/2026 to 15/01/2026 · $10.00');
    expect(cells[5]).toContain('$0.20 per transaction from 16/01/2026 to 31/01/2026 · $4.00');
  });

  /**
   * The repair of issue #1443: $0.10 on 1-10 December, $0.20 on 11-20 and $0.10 again on 21-31, one
   * sale a day. The returning amount is one set of terms over **two** stretches, and the page names
   * both of them, so no line reads as covering the days the $0.20 charged.
   */
  const returningParty = () => party({
    paidTo: 'JNV Vending', commissionType: null, commissionRate: null, basis: null, amountPerTransaction: null,
    eligibleSales: 62, chargedTransactionCount: 31, commissionDue: 4.1,
    segments: [
      segment({ commissionType: 1, commissionRate: null, basis: null, amountPerTransaction: 0.1, ranges: [{ from: '2026-12-01T00:00:00', to: '2026-12-10T00:00:00' }, { from: '2026-12-21T00:00:00', to: '2026-12-31T00:00:00' }], eligibleSales: 42, chargedTransactionCount: 21, commissionDue: 2.1 }),
      segment({ commissionType: 1, commissionRate: null, basis: null, amountPerTransaction: 0.2, ranges: [{ from: '2026-12-11T00:00:00', to: '2026-12-20T00:00:00' }], eligibleSales: 20, chargedTransactionCount: 10, commissionDue: 2 })
    ]
  });
  const returningRow = () => rebelRow({
    parties: [
      party({
        paidTo: 'Site', commissionType: 1, commissionRate: null, basis: null, amountPerTransaction: 0.2,
        eligibleSales: 160, chargedTransactionCount: 40, commissionDue: 8,
        segments: [segment({ commissionType: 1, commissionRate: null, basis: null, amountPerTransaction: 0.2, eligibleSales: 160, chargedTransactionCount: 40, commissionDue: 8 })]
      }),
      returningParty()
    ],
    commissionDue: 12.1
  });
  const returningLine = '$0.10 per transaction from 01/12/2026 to 10/12/2026 and from 21/12/2026 to 31/12/2026 · $2.10';
  const betweenLine = '$0.20 per transaction from 11/12/2026 to 20/12/2026 · $2.00';

  it('names both stretches of a party that returned to an amount it was paid earlier, in the table, Details and Print', async () => {
    const returning = returningRow();
    const { fixture, host, component } = await render(undefined, report([returning]));

    const summary = Array.from(host.querySelectorAll('[data-testid="commission-party-row"]')).map(cellsOf)[1];
    expect(summary[5]).toContain(returningLine);
    expect(summary[5]).toContain(betweenLine);
    // The days the $0.20 charged are named by that amount alone, never by the $0.10 line.
    expect(summary[5]).not.toContain('$0.10 per transaction from 01/12/2026 to 31/12/2026');
    expect(summary[6]).toBe('$4.10');

    component.selected = returning;
    fixture.detectChanges();
    const breakdown = host.querySelector('[data-testid="commission-party-breakdown"]')!;
    const jnv = cellsOf(breakdown.querySelectorAll('tbody tr')[1]);
    expect(jnv[1]).toContain(returningLine);
    expect(jnv[1]).toContain(betweenLine);

    let printed = '';
    const popup = { document: { write: (html: string) => (printed += html), close: () => undefined }, focus: () => undefined, print: () => undefined };
    const open = jest.spyOn(window, 'open').mockReturnValue(popup as unknown as Window);
    component.printDetails();
    open.mockRestore();
    expect(printed).toContain(returningLine);
    expect(printed).toContain(betweenLine);
  });

  /**
   * Adjacent agreements with identical terms - $0.10 ended on 15 January and $0.10 restarted on the
   * 16th - are one segment over one unbroken stretch, so the party reads exactly as a party paid one
   * agreement does: its amount beside it and no date line at all.
   */
  it('shows a party whose adjacent identical terms merged into one stretch exactly as a one-agreement party', async () => {
    const merged = rebelRow({
      parties: [party({
        paidTo: 'JNV Vending', commissionType: 1, commissionRate: null, basis: null, amountPerTransaction: 0.1,
        eligibleSales: 160, chargedTransactionCount: 40, commissionDue: 4,
        segments: [segment({ commissionType: 1, commissionRate: null, basis: null, amountPerTransaction: 0.1, ranges: [{ from: '2026-01-01T00:00:00', to: '2026-01-31T00:00:00' }], eligibleSales: 160, chargedTransactionCount: 40, commissionDue: 4 })]
      })],
      commissionDue: 4
    });
    const { fixture, host, component } = await render(undefined, report([merged]));

    const cells = cellsOf(host.querySelector('tbody tr')!);
    expect(cells[5]).toBe('$0.10 per transaction');
    expect(cells[5]).not.toContain('from');

    component.selected = merged;
    fixture.detectChanges();
    const breakdown = host.querySelector('[data-testid="commission-party-breakdown"]')!;
    expect(cellsOf(breakdown.querySelectorAll('tbody tr')[0])[1]).toBe('$0.10 per transaction');
  });

  /**
   * One amount either side of ten days no agreement of the party covers: the page names both stretches
   * even though one set of terms charged them, because the amount beside the party cannot say which
   * dates it covered, and the API's own reason for the partial subtotal stays beside it.
   */
  it('names both stretches of one amount when the party had a break in its coverage, with the reason', async () => {
    const broken = rebelRow({
      parties: [party({
        paidTo: 'JNV Vending', commissionType: 1, commissionRate: null, basis: null, amountPerTransaction: 0.1,
        eligibleSales: 42, chargedTransactionCount: 21, commissionDue: 2.1, isComplete: false,
        hasConfigurationGap: true, dataQuality: "This party's commission agreements do not cover one or more of the period's sales, so the amount shown for it is partial.",
        segments: [segment({ commissionType: 1, commissionRate: null, basis: null, amountPerTransaction: 0.1, ranges: [{ from: '2026-12-01T00:00:00', to: '2026-12-10T00:00:00' }, { from: '2026-12-21T00:00:00', to: '2026-12-31T00:00:00' }], eligibleSales: 42, chargedTransactionCount: 21, commissionDue: 2.1 })]
      })],
      commissionDue: 2.1
    });
    const { fixture, host, component } = await render(undefined, report([broken]));

    expect(cellsOf(host.querySelector('tbody tr')!)[5]).toContain(returningLine);

    component.selected = broken;
    fixture.detectChanges();
    const breakdown = host.querySelector('[data-testid="commission-party-breakdown"]')!;
    const cells = cellsOf(breakdown.querySelectorAll('tbody tr')[0]);
    expect(cells[1]).toContain(returningLine);
    expect(cells[3]).toContain('so the amount shown for it is partial.');

    let printed = '';
    const popup = { document: { write: (html: string) => (printed += html), close: () => undefined }, focus: () => undefined, print: () => undefined };
    const open = jest.spyOn(window, 'open').mockReturnValue(popup as unknown as Window);
    component.printDetails();
    open.mockRestore();
    expect(printed).toContain(returningLine);
  });

  it('shows only labelled eligible sales for a party whose percentage rate changed', async () => {
    const rateChanged = row({ parties: [party({ commissionType: null, commissionRate: null, basis: null, eligibleSales: 1000, chargedTransactionCount: 0 })] });
    const { host } = await render(undefined, report([rateChanged]));

    expect(cellsOf(host.querySelector('tbody tr')!)[4]).toBe('$1,000.00 eligible sales');
  });

  it('shows a party charged on one set of terms exactly as before, with no segment line of its own', async () => {
    const { host, reporting } = await render(undefined, report([rebelRow()]));

    const parties = Array.from(host.querySelectorAll('[data-testid="commission-party-row"]')).map(cellsOf);
    expect(parties[1]).toEqual(['Rebel,', 'JNV Vending', '', '—', '40 transactions', '$0.10 per transaction', '$4.00', '']);
    expect(reporting.siteCommissionAgreements).not.toHaveBeenCalled();
  });

  it('shows a party whose subtotal is partial with the reason the API gave', async () => {
    const partial = rebelRow({
      parties: [party({ paidTo: 'Site', commissionType: 1, commissionRate: null, basis: null, amountPerTransaction: 0.2, chargedTransactionCount: 40, eligibleSales: 160, commissionDue: 8, isComplete: false, dataQuality: 'Site: some sales have no agreement.' })]
    });
    const { fixture, host } = await render(undefined, report([partial]));
    fixture.componentInstance.selected = partial;
    fixture.detectChanges();

    expect(host.querySelector('[data-testid="commission-party-breakdown"]')!.textContent).toContain('Site: some sales have no agreement.');
  });

  it('includes the per-party breakdown and the site total in Print details', async () => {
    const { fixture, component } = await render(undefined, report([rebelRow()]));
    component.selected = rebelRow();
    fixture.detectChanges();
    let printed = '';
    const popup = {
      document: { write: (html: string) => (printed += html), close: () => undefined },
      focus: () => undefined,
      print: () => undefined,
    };
    const open = jest.spyOn(window, 'open').mockReturnValue(popup as unknown as Window);

    component.printDetails();
    open.mockRestore();

    expect(printed).toContain('Commission by party');
    expect(printed).toContain('<td>JNV Vending</td><td>$0.10 per transaction</td><td>40 transactions</td><td>$4.00</td>');
    expect(printed).toContain('<td>Site</td><td>$0.20 per transaction</td><td>40 transactions</td><td>$8.00</td>');
    expect(printed).toContain('<strong>Site total</strong>');
    expect(printed).toContain('<strong>$12.00</strong>');
  });
});
