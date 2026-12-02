import { TestBed } from '@angular/core/testing';
import { ActivatedRoute } from '@angular/router';
import { of } from 'rxjs';
import { ReconciliationReportComponent } from './reconciliation-report.component';
import { ReconciliationPeriod, ReconciliationReport, ReportingService } from '../../services/reporting.service';
import { MachineService } from '../../services/machine.service';
import { BusinessTimeZoneService } from '../../formatting/business-time-zone.service';
import {
  provideNayaxConnectionStatus,
  providerAvailabilityDouble
} from '../../provider/provider-availability.spec-helpers';

function createComponent(): ReconciliationReportComponent {
  const route = {} as unknown as ActivatedRoute;
  const reports = {} as unknown as ReportingService;
  const machines = { getAll: () => of([]) } as unknown as MachineService;
  const businessTimeZone = { timeZoneId: null } as unknown as BusinessTimeZoneService;
  return new ReconciliationReportComponent(route, reports, machines, providerAvailabilityDouble(), businessTimeZone);
}

describe('ReconciliationReportComponent statusClass (issue #419 Material restyle)', () => {
  it('maps Reconciled to the shared success badge class', () => {
    expect(createComponent().statusClass('Reconciled')).toBe('badge-success');
  });

  it('maps Mismatch to the shared danger badge class', () => {
    expect(createComponent().statusClass('Mismatch')).toBe('badge-danger');
  });

  it('maps any other status to the shared warning badge class', () => {
    expect(createComponent().statusClass('Pending')).toBe('badge-warning');
  });
});

const quality = {
  missingStatus: false, historicalCostUnavailable: true, gstClassificationMissing: false,
  commissionNotPersisted: true, containsUnmappedProducts: false, notes: [] as string[]
};

function period(overrides: Partial<ReconciliationPeriod> = {}): ReconciliationPeriod {
  return {
    from: '2026-06-01T00:00:00Z', to: '2026-06-10T00:00:00Z',
    totalVendingSales: 4231.55, cardSales: 3880.2, cashSales: 351.35,
    cardTransactionSales: 3880.2, nayaxReportedGrossCardSales: 3875.6,
    cardTransactionCount: 1284, nayaxReportedCardTransactionCount: 1283, countDifference: 1,
    totalTransactionCount: 1402, cashTransactionCount: 118,
    grossDifference: 4.6, grossStatus: 'Mismatch',
    processingFeesExGst: 112.34, feeGst: 11.23, otherFees: 8.5, adjustments: 0,
    adjustmentsSupported: false,
    expectedNetReimbursement: 3743.53, actualNetReimbursement: 3743.53,
    settlementDifference: 0, settlementStatus: 'Reconciled', status: 'Mismatch',
    payoutDate: '2026-06-18T00:00:00Z', dataQuality: { ...quality },
    ...overrides
  };
}

function report(periodRows: ReconciliationPeriod[], overrides: Partial<ReconciliationReport> = {}): ReconciliationReport {
  return {
    from: '2026-06-01', to: '2026-06-30', nayaxSales: 11640.6, importedReimbursement: 11626.8,
    difference: 13.8, tolerance: 0.01, isMatch: false, dataQuality: { ...quality },
    totalVendingSales: 12694.65, cardSales: 11640.6, cashSales: 1054.05,
    totalTransactionCount: 4206, cashTransactionCount: 354,
    cardTransactionSales: 11640.6, nayaxReportedGrossCardSales: 11626.8,
    nayaxReportedCardTransactionCount: 3849, grossDifference: 13.8, grossStatus: 'Mismatch',
    processingFeesExGst: 337.02, feeGst: 33.69, otherFees: 25.5, adjustments: 0,
    expectedNetReimbursement: 11230.59, actualNetReimbursement: 11230.59, settlementDifference: 0,
    adjustmentsSupported: false, settlementStatus: 'Reconciled', status: 'Mismatch',
    periodRows,
    totals: {
      totalVendingSales: 12694.65, cardSales: 11640.6, cashSales: 1054.05,
      cardTransactionSales: 11640.6, nayaxReportedGrossCardSales: 11626.8,
      cardTransactionCount: 3850, nayaxReportedCardTransactionCount: 3849, countDifference: 1,
      totalTransactionCount: 4206, cashTransactionCount: 354,
      grossDifference: 13.8, processingFeesExGst: 337.02, feeGst: 33.69, otherFees: 25.5,
      adjustments: 0, adjustmentsSupported: false,
      expectedNetReimbursement: 11230.59, actualNetReimbursement: 11230.59,
      settlementDifference: 0, grossStatus: 'Mismatch', settlementStatus: 'Reconciled', status: 'Mismatch'
    },
    ...overrides
  };
}

async function render(periodRows: ReconciliationPeriod[] = [period()], overrides: Partial<ReconciliationReport> = {}) {
  await TestBed.configureTestingModule({
    imports: [ReconciliationReportComponent],
    providers: [
      { provide: ActivatedRoute, useValue: {} },
      { provide: ReportingService, useValue: { reconciliation: jest.fn(() => of(report(periodRows, overrides))) } },
      { provide: MachineService, useValue: { getAll: jest.fn(() => of([])) } },
      provideNayaxConnectionStatus()
    ]
  }).compileComponents();

  const fixture = TestBed.createComponent(ReconciliationReportComponent);
  fixture.detectChanges();
  return { host: fixture.nativeElement as HTMLElement };
}

/**
 * Issue #452: the twelve-column period table overflowed the desktop content area. The fix is
 * layout-only, and jsdom cannot measure a layout, so these assertions pin the three decisions
 * that make the width budget work - the table card reclaims the duplicated page gutter, the
 * cells use the compact horizontal padding, and secondary text wraps instead of widening a
 * column - plus the invariant that no column, amount or status was dropped to achieve it.
 */
describe('ReconciliationReportComponent period table width (issue #452)', () => {
  afterEach(() => TestBed.resetTestingModule());

  function periodTable(host: HTMLElement): HTMLTableElement {
    const table = host.querySelector<HTMLTableElement>('.overflow-x-auto table');
    expect(table).not.toBeNull();
    return table!;
  }

  it('keeps the period table inside a contained horizontal scroll area', async () => {
    const { host } = await render();

    const scrollArea = host.querySelector('.overflow-x-auto');
    expect(scrollArea).not.toBeNull();
    expect(Array.from(scrollArea!.classList)).toEqual(expect.arrayContaining(['card', 'overflow-x-auto']));
    expect(scrollArea!.querySelector('table')).not.toBeNull();
  });

  it('reclaims the duplicated horizontal page gutter so the table uses the full main-content width', async () => {
    const { host } = await render();

    // The shell wrapper already supplies the #410 page gutter, and `.page` adds a second one.
    // The wide table card cancels that second gutter from the sm breakpoint upwards.
    expect(Array.from(host.querySelector('.overflow-x-auto')!.classList)).toContain('sm:-mx-6');
  });

  it('lets the table narrow onto the desktop content width while keeping a readable floor below it', async () => {
    const { host } = await render();

    const classes = Array.from(periodTable(host).classList);
    expect(classes).toEqual(expect.arrayContaining(['table', 'min-w-[1120px]', 'xl:min-w-0']));
  });

  it('uses compact horizontal cell padding on every period column', async () => {
    const { host } = await render();

    const cells = Array.from(periodTable(host).querySelectorAll<HTMLTableCellElement>('th, td'));
    expect(cells).toHaveLength(36);
    for (const cell of cells) {
      expect(Array.from(cell.classList)).toEqual(expect.arrayContaining(['table-cell', 'px-2']));
    }
  });

  it('wraps the secondary count and payout lines instead of letting one word widen a column', async () => {
    const { host } = await render();

    const secondaryLines = Array.from(periodTable(host).querySelectorAll<HTMLElement>('tbody .value-muted'));
    expect(secondaryLines.length).toBeGreaterThan(0);
    for (const line of secondaryLines) {
      expect(Array.from(line.classList)).toContain('break-words');
    }
  });

  it('still renders every column, amount, count and status of a period row', async () => {
    const { host } = await render([period()]);

    const headers = Array.from(periodTable(host).querySelectorAll('thead th')).map((th) => th.textContent?.trim());
    expect(headers).toEqual([
      'Period', 'Vending sales', 'Card sales', 'Nayax gross card', 'Gross difference',
      'Fees (ex GST)', 'Fee GST', 'Other fees', 'Expected net', 'Actual net', 'Settlement', 'Status'
    ]);

    const row = periodTable(host).querySelector('tbody tr')!;
    const text = row.textContent ?? '';
    expect(text).toContain('01/06/2026');
    expect(text).toContain('10/06/2026');
    expect(text).toContain('Payout 18/06/2026');
    expect(text).toContain('$4,231.55');
    expect(text).toContain('$3,880.20');
    expect(text).toContain('$3,875.60');
    expect(text).toContain('$112.34');
    expect(text).toContain('$11.23');
    expect(text).toContain('$8.50');
    expect(text).toContain('$3,743.53');
    expect(text).toContain('1402 transactions');
    expect(text).toContain('118 cash');
    expect(text).toContain('1284 card transactions');
    expect(text).toContain('1283 transactions');
    expect(row.querySelectorAll('.badge')).toHaveLength(3);
  });

  it('keeps the totals row and its full financial values', async () => {
    const { host } = await render();

    const totals = periodTable(host).querySelector('tfoot tr')!;
    expect(totals.textContent).toContain('Total');
    expect(totals.textContent).toContain('$12,694.65');
    expect(totals.textContent).toContain('$11,640.60');
    expect(totals.textContent).toContain('$11,230.59');
    expect(totals.querySelectorAll('td')).toHaveLength(12);
  });
});

/**
 * Issue #477: the reconciliation page separates three different things - an actual problem with the
 * requested period, the ordinary transaction outcomes it leaves out, and how the report calculates
 * what it shows. The data-quality section is driven entirely by the API's conditional notes, so a
 * clean period has none at all.
 */
describe('ReconciliationReportComponent diagnostics and calculation help (issue #477)', () => {
  afterEach(() => TestBed.resetTestingModule());

  it('hides the data-quality section when the API reports no problem', async () => {
    const { host } = await render();

    expect(host.querySelector('[data-testid="data-quality-notes"]')).toBeNull();
  });

  it('shows each reported problem as a prominent data-quality warning', async () => {
    const notes = [
      'No imported Nayax reimbursement period falls entirely inside 2026-06-01 to 2026-06-30, so recorded card sales cannot be compared with a Nayax payout.',
      '2 Nayax transaction(s) have no status ID and are excluded from completed sales.'
    ];
    const { host } = await render([period()], { dataQuality: { ...quality, notes } });

    const section = host.querySelector('[data-testid="data-quality-notes"]');
    expect(section).not.toBeNull();
    expect(Array.from(section!.classList)).toContain('alert-warning');
    const items = Array.from(section!.querySelectorAll('li')).map((li) => li.textContent?.trim());
    expect(items).toEqual(notes);
  });

  it('lists cancelled, declined, refunded and pending transactions as neutral exclusions with their counts', async () => {
    const { host } = await render([period()], {
      pendingTransactionCount: 2, refundedTransactionCount: 1,
      declinedOrCancelledTransactionCount: 17, unknownStatusTransactionCount: 1,
      missingStatusTransactionCount: 3
    });

    const section = host.querySelector('[data-testid="excluded-transactions"]');
    expect(section).not.toBeNull();
    expect(Array.from(section!.classList)).not.toContain('alert-danger');
    const items = Array.from(section!.querySelectorAll('li')).map((li) => li.textContent?.trim());
    expect(items).toEqual([
      'Pending: 2',
      'Refunded: 1',
      'Cancelled or declined: 17',
      'Unrecognised status: 1',
      'No status recorded: 3'
    ]);
  });

  it('hides the exclusions section when every transaction in the period was completed', async () => {
    const { host } = await render();

    expect(host.querySelector('[data-testid="excluded-transactions"]')).toBeNull();
  });

  it('keeps the adjustments assumption beside the adjustments figure', async () => {
    const { host } = await render();

    const assumption = host.querySelector('[data-testid="adjustments-assumption"]');
    expect(assumption).not.toBeNull();
    expect(assumption!.textContent).toContain('Reimbursement adjustments are not imported');
    expect(assumption!.textContent).toContain('assumes $0.00');
  });

  it('offers collapsed, keyboard-reachable calculation help that explains the reconciliation method', async () => {
    const { host } = await render();

    const help = host.querySelector<HTMLDetailsElement>('[data-testid="calculation-help"]');
    expect(help).not.toBeNull();
    expect(help!.tagName).toBe('DETAILS');
    expect(help!.open).toBe(false);
    expect(help!.querySelector('summary')?.textContent).toContain('How this report is calculated');
    const text = help!.textContent ?? '';
    expect(text).toContain('card sales');
    expect(text).toContain('$0.01');
    expect(text).toContain('coverage dates');
  });
});

/**
 * Issue #1262: the headline compares only the matched payout periods, so card sales on days Nayax
 * has not paid yet, and in a payout that extends past the selected dates, are shown as their own
 * figures beside it rather than as a difference.
 */
describe('ReconciliationReportComponent card sales outside the compared periods (issue #1262)', () => {
  afterEach(() => TestBed.resetTestingModule());

  it('shows card sales not yet reimbursed and those in a cut payout beside the headline', async () => {
    const { host } = await render([period()], { notYetReimbursedCardSales: 60, partlyCoveredPayoutCardSales: 40 });

    expect(host.querySelector('[data-testid="not-yet-reimbursed"]')!.textContent).toContain('60.00');
    expect(host.querySelector('[data-testid="partly-covered-payout-sales"]')!.textContent).toContain('40.00');
  });

  it('shows neither line when every card sale is in a compared period', async () => {
    const { host } = await render([period()], { notYetReimbursedCardSales: 0, partlyCoveredPayoutCardSales: 0 });

    expect(host.querySelector('[data-testid="not-yet-reimbursed"]')).toBeNull();
    expect(host.querySelector('[data-testid="partly-covered-payout-sales"]')).toBeNull();
  });

  it('explains the one shared rule and the not-yet-reimbursed figure in the calculation help', async () => {
    const { host } = await render();

    const text = host.querySelector('[data-testid="calculation-help"]')!.textContent ?? '';
    expect(text).toContain('same rule the Daily and Bookkeeping reports use');
    expect(text).toContain('not yet reimbursed');
  });
});
