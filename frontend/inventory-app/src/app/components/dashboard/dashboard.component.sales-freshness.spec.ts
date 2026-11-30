import { HttpErrorResponse, HttpHeaders } from '@angular/common/http';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { Observable, of, throwError } from 'rxjs';
import { DashboardComponent } from './dashboard.component';
import { DashboardSummary, Machine, ReorderAlertListing, Site } from '../../models/models';
import { ProductService } from '../../services/product.service';
import { MachineService } from '../../services/machine.service';
import { NayaxSaleReviewService } from '../../services/nayax-sale-review.service';
import { InventoryCostAttentionService } from '../../services/inventory-cost-attention.service';
import { CatalogueReviewAttentionService } from '../../services/catalogue-review-attention.service';
import { RolePreviewService } from '../../role-preview/role-preview.service';
import { PlatformDiagnosticsAccessService } from '../../services/platform-diagnostics-access.service';
import { SalesHistoryReminderService } from '../../services/sales-history-reminder.service';
import { ProviderAvailabilityService } from '../../provider/provider-availability.service';
import { SiteService } from '../../services/site.service';
import { NayaxSalesSyncResult, NayaxSalesSyncService } from '../../services/nayax-sales-sync.service';
import { DashboardService } from '../../services/dashboard.service';
import { ProductPurchaseCostService } from '../../services/product-purchase-cost.service';
import { CheapestSupplierService } from '../../services/cheapest-supplier.service';
import { AccessService } from '../../access/access.service';
import { BusinessSettingsService } from '../../services/business-settings.service';
import { BusinessTimeZoneService } from '../../formatting/business-time-zone.service';
import { SupportSessionService } from '../../support-session/support-session.service';

/**
 * The Dashboard's side of the recent-sync skip (issue #843, part of parent #839).
 *
 * The page calls `POST api/nayax-sales-sync` on arrival, and the server now has three answers to it:
 * the run happened (`204`), the sales were already synchronized moments ago (`200`), or the run limit
 * refused it (`429`). The first two are both "these figures are current" and must read as that; only
 * the third and a real failure carry a notice. The operator can still ask for a fresh read, and the
 * Refresh control is the only thing that forces one.
 */

const SUMMARY: DashboardSummary = {
  asOfUtc: '2026-10-23T09:30:00Z',
  businessDate: '2026-10-23T00:00:00Z',
  needsRefill: {
    machinesNeedingRefill: 0,
    machinesWithEmptySelections: 0,
    machinesWithLowSelections: 0,
    emptySelectionCount: 0,
    lowSelectionCount: 0,
    machinesEvaluated: 3,
    selectionsEvaluated: 12
  },
  needsOrdering: { productsNeedingOrdering: 0, productsEvaluated: 10, mode: 'MachineAware' },
  inventory: {
    inventoryValueAtCost: 100,
    isInventoryValueComplete: true,
    productsWithUnknownCost: 0,
    productCount: 10,
    unitsInStorage: 50
  }
};

/** The business with no usable Nayax connection: its refill card carries the reason instead. */
const NOT_CONNECTED_SUMMARY: DashboardSummary = {
  ...SUMMARY,
  needsRefill: { available: false, reason: 'NayaxNotConnected' }
};

/** The run that happened, for a business that is not live via SQS - today's ordinary answer. */
const RAN: NayaxSalesSyncResult = {
  wasRecentlySynced: false,
  wasBusy: false,
  lastSyncedAtUtc: null,
  liveViaSqs: false,
  lastSqsMessageReceivedAtUtc: null,
  sqsNotLiveReason: 'NoSender'
};

function recentlySynced(lastSyncedAtUtc: string): NayaxSalesSyncResult {
  return {
    wasRecentlySynced: true,
    wasBusy: false,
    lastSyncedAtUtc,
    liveViaSqs: false,
    lastSqsMessageReceivedAtUtc: null,
    sqsNotLiveReason: 'NoSender'
  };
}

/**
 * The live-via-SQS answer (issue #1106): the server read nothing because this business's sales
 * arrive from the queue. It carries no synced instant at all, which is the point - nothing was
 * synchronized.
 */
function liveViaSqs(lastSqsMessageReceivedAtUtc: string | null): NayaxSalesSyncResult {
  return {
    wasRecentlySynced: false,
    wasBusy: false,
    lastSyncedAtUtc: null,
    liveViaSqs: true,
    lastSqsMessageReceivedAtUtc,
    sqsNotLiveReason: null
  };
}

const MACHINE: Machine = {
  machineID: 1,
  localMachineId: 501,
  machineName: 'Machine A',
  machineNumber: 'A1',
  todayGrossRevenue: 12,
  currentWeekGrossRevenue: 34,
  lastWeekGrossRevenue: 56,
  twoWeeksAgoGrossRevenue: 78,
  todayDirectProfit: 1,
  twoWeeksAgoDirectProfit: 2,
  lastWeekDirectProfit: 3,
  currentWeekDirectProfit: 4,
  previousComparableWeekGrossRevenue: 90,
  previousComparableWeekDirectProfit: 5,
  monthToDateGrossRevenue: 100,
  monthToDateDirectProfit: 6,
  profitabilityStatus: null
};

const SITE: Site = {
  siteId: 1,
  siteName: 'Site A',
  machineCount: 1,
  totalStockPercentage: 50,
  lowProductCount: 0,
  emptyProductCount: 0,
  todayRevenue: 12,
  currentWeekRevenue: 34,
  previousComparableWeekRevenue: 90
};

const NO_ALERTS: ReorderAlertListing = { products: [], mode: 'MachineAware', machineNeedUnavailableReason: null };

interface Doubles {
  summary$?: Observable<DashboardSummary>;
  syncLatest?: (force?: boolean) => Observable<NayaxSalesSyncResult>;
  sessionActive?: Observable<boolean>;
}

function createComponent(doubles: Doubles = {}): DashboardComponent {
  return new DashboardComponent(
    { getLowStock: () => of(NO_ALERTS) } as unknown as ProductService,
    { getAll: () => of([MACHINE]) } as unknown as MachineService,
    { getAll: () => of([SITE]) } as unknown as SiteService,
    { syncLatest: doubles.syncLatest ?? (() => of(RAN)) } as unknown as NayaxSalesSyncService,
    { getSummary: () => doubles.summary$ ?? of(SUMMARY) } as unknown as DashboardService,
    { getSummariesBatched: () => of([]) } as unknown as ProductPurchaseCostService,
    { active$: doubles.sessionActive ?? of(false) } as unknown as SupportSessionService,
    { allows: () => of(true) } as unknown as AccessService
  );
}

async function renderDashboard(doubles: Doubles = {}): Promise<HTMLElement> {
  await TestBed.configureTestingModule({
    imports: [DashboardComponent],
    providers: [
      provideRouter([]),
      { provide: ProductService, useValue: { getLowStock: () => of(NO_ALERTS) } },
      { provide: MachineService, useValue: { getAll: () => of([MACHINE]) } },
      { provide: NayaxSaleReviewService, useValue: { summary: () => of({ needsReviewCount: 0, notCountedCount: 0 }) } },
      { provide: InventoryCostAttentionService, useValue: { list: () => of([]) } },
      // Issue #1352's alert owns its own gates; stubbed here with nothing waiting.
      { provide: CatalogueReviewAttentionService, useValue: { read: () => of({ unimportedProductCount: 0, examples: [] }) } },
      { provide: SalesHistoryReminderService, useValue: { read: () => of({ shown: false, firstSalesImportAtUtc: null, firstSalesImportBy: null, dismissedAtUtc: null, dismissedBy: null }), dismiss: () => of(undefined) } },
      { provide: PlatformDiagnosticsAccessService, useValue: { granted$: of(false) } },
      { provide: RolePreviewService, useValue: { active$: of(false) } },
      { provide: ProviderAvailabilityService, useValue: { featureOffered: () => of(true) } },
      { provide: SiteService, useValue: { getAll: () => of([SITE]) } },
      {
        provide: NayaxSalesSyncService,
        useValue: { syncLatest: doubles.syncLatest ?? (() => of(RAN)) }
      },
      { provide: DashboardService, useValue: { getSummary: () => doubles.summary$ ?? of(SUMMARY) } },
      { provide: ProductPurchaseCostService, useValue: { getSummariesBatched: () => of([]) } },
      { provide: CheapestSupplierService, useValue: { getSummary: () => of({ displayBasis: 'ExGst', products: [] }) } },
      { provide: AccessService, useValue: { access$: of({ status: 'unread' }), allows: () => of(false) } },
      { provide: SupportSessionService, useValue: { active$: doubles.sessionActive ?? of(false) } },
      // The composed legacy-business-settings prompt is its own component's subject, and stays
      // hidden here, exactly as `dashboard.component.spec.ts` keeps it.
      { provide: BusinessSettingsService, useValue: { get: () => of(null), saved$: of(null) } },
      // The business's own timezone, which is what a displayed clock time is rendered in.
      { provide: BusinessTimeZoneService, useValue: { timeZoneId: 'Australia/Sydney' } }
    ]
  }).compileComponents();

  const fixture = TestBed.createComponent(DashboardComponent);
  fixture.detectChanges();
  return fixture.nativeElement as HTMLElement;
}

/** An instant `minutes` ago, so a rendering test needs no control over the clock. */
function minutesAgo(minutes: number): string {
  return new Date(Date.now() - minutes * 60_000).toISOString();
}

function refreshButton(host: HTMLElement): HTMLButtonElement | null {
  return host.querySelector('[data-testid="refresh-sales"]');
}

describe('DashboardComponent recent sales sync (issue #843)', () => {
  it('reports when the sales were synced from the instant a skipped run carried', () => {
    jest.useFakeTimers().setSystemTime(new Date('2026-10-23T09:05:00Z'));
    try {
      const component = createComponent({
        syncLatest: () => of(recentlySynced('2026-10-23T09:03:00Z'))
      });

      component.ngOnInit();

      expect(component.salesSyncedAtUtc).toBe('2026-10-23T09:03:00Z');
      expect(component.salesSyncedLabel).toBe('Sales synced 2 min ago');
      // Not a failure, and not the run limit's notice either.
      expect(component.isSalesSyncFailed).toBe(false);
      expect(component.isSalesSyncRecentlyRefreshed).toBe(false);
    } finally {
      jest.useRealTimers();
    }
  });

  it('still loads the persisted Sites and Machines on a skipped run', () => {
    const component = createComponent({ syncLatest: () => of(recentlySynced('2026-10-23T09:03:00Z')) });

    component.ngOnInit();

    expect(component.machines).toEqual([MACHINE]);
    expect(component.sites).toEqual([SITE]);
  });

  it('says the sales were just synced when the run actually happened', () => {
    const component = createComponent();

    component.ngOnInit();

    expect(component.salesSyncedAtUtc).not.toBeNull();
    expect(component.salesSyncedLabel).toBe('Sales synced just now');
  });

  it('rounds a whole minute down and never reports a negative age', () => {
    jest.useFakeTimers().setSystemTime(new Date('2026-10-23T09:05:30Z'));
    try {
      const component = createComponent({ syncLatest: () => of(recentlySynced('2026-10-23T09:04:00Z')) });
      component.ngOnInit();
      expect(component.salesSyncedLabel).toBe('Sales synced 1 min ago');

      // A browser clock behind the server's would otherwise read as a future sync.
      const ahead = createComponent({ syncLatest: () => of(recentlySynced('2026-10-23T09:09:00Z')) });
      ahead.ngOnInit();
      expect(ahead.salesSyncedLabel).toBe('Sales synced just now');
    } finally {
      jest.useRealTimers();
    }
  });

  it('knows nothing about the freshness when the sync failed, and keeps the failure notice', () => {
    const component = createComponent({ syncLatest: () => throwError(() => new Error('Nayax unavailable')) });

    component.ngOnInit();

    expect(component.isSalesSyncFailed).toBe(true);
    expect(component.salesSyncedAtUtc).toBeNull();
    expect(component.salesSyncedLabel).toBeNull();
  });

  it("shows the business's run limit exactly as today, and claims no freshness from it (issue #681)", () => {
    const component = createComponent({
      syncLatest: () =>
        throwError(() => new HttpErrorResponse({ status: 429, headers: new HttpHeaders({ 'Retry-After': '90' }) }))
    });

    component.ngOnInit();

    expect(component.isSalesSyncRecentlyRefreshed).toBe(true);
    expect(component.isSalesSyncFailed).toBe(false);
    expect(component.salesSyncedAtUtc).toBeNull();
    expect(component.machines).toEqual([MACHINE]);
  });

  it('forces the run when Refresh is pressed, and only then', () => {
    const syncLatest = jest.fn((_force?: boolean) => of(recentlySynced('2026-10-23T09:03:00Z')));
    const component = createComponent({ syncLatest });

    component.ngOnInit();
    expect(syncLatest).toHaveBeenLastCalledWith(false);

    component.refreshSales();
    expect(syncLatest).toHaveBeenLastCalledWith(true);
    expect(syncLatest).toHaveBeenCalledTimes(2);
  });

  it('reloads Sites and Machines from the forced run', () => {
    const component = createComponent();
    component.ngOnInit();
    component.machines = [];
    component.sites = [];

    component.refreshSales();

    expect(component.machines).toEqual([MACHINE]);
    expect(component.sites).toEqual([SITE]);
  });

  it('offers no Refresh inside a support session, where the call could only be refused', () => {
    const component = createComponent({ sessionActive: of(true) });

    component.ngOnInit();

    expect(component.isSalesRefreshShown).toBe(false);
    expect(component.isSalesSyncSkippedInSupportView).toBe(true);
  });

  it('offers no Refresh for a business with no usable sales provider', () => {
    const component = createComponent({ summary$: of(NOT_CONNECTED_SUMMARY) });

    component.ngOnInit();

    expect(component.isSalesRefreshShown).toBe(false);
  });
});

describe('DashboardComponent sales freshness rendering (issue #843)', () => {
  it('renders the age of the sales and a Refresh control', async () => {
    const host = await renderDashboard({ syncLatest: () => of(recentlySynced(minutesAgo(4))) });

    expect(host.textContent).toContain('Sales synced 4 min ago');
    expect(refreshButton(host)).not.toBeNull();
    // A skip is not a failure and not "not synchronized".
    expect(host.textContent).not.toContain('Latest Nayax sales could not be synchronized.');
  });

  /**
   * The clock time behind the relative label is the business's own wall-clock time (issue #499's
   * `businessDateTime`), so an operator in Sydney reads a Sydney time rather than the browser's
   * accidental zone or UTC.
   */
  it('carries the business wall-clock time of the sync beside the relative label', async () => {
    const host = await renderDashboard({ syncLatest: () => of(recentlySynced('2026-10-23T09:01:00Z')) });

    const label = host.querySelector('[data-testid="sales-synced-at"]');
    // 09:01 UTC is 20:01 on 23/10/2026 in Sydney (AEDT, UTC+11).
    expect(label?.getAttribute('title')).toContain('23/10/2026');
    expect(label?.getAttribute('title')).toContain('08:01 pm');
  });

  it('renders no freshness label at all when the synchronization failed', async () => {
    const host = await renderDashboard({ syncLatest: () => throwError(() => new Error('Nayax unavailable')) });

    expect(host.querySelector('[data-testid="sales-synced-at"]')).toBeNull();
    expect(host.textContent).toContain('Latest Nayax sales could not be synchronized.');
    // The operator can still ask for a fresh read, which is the point of the control.
    expect(refreshButton(host)).not.toBeNull();
  });

  it('forces a run when the rendered Refresh control is pressed', async () => {
    const syncLatest = jest.fn((_force?: boolean) => of(RAN));
    const host = await renderDashboard({ syncLatest });

    refreshButton(host)?.click();

    expect(syncLatest).toHaveBeenLastCalledWith(true);
  });
});

/**
 * The live-via-SQS freshness line (issue #1106, child of #1100).
 *
 * A business whose sales arrive from the shared Nayax SQS queue is not synchronized on load at all,
 * so the page must not claim an age for figures no request produced. It says what is true instead -
 * the sales are live, and when the queue last delivered one - and a quiet queue says so plainly
 * rather than looking like a failure. Everything else on the page is unchanged: the persisted
 * figures are loaded, no notice is shown, and Refresh still forces a full read.
 */
describe('DashboardComponent live from Nayax (issue #1106)', () => {
  it('reports the sales as live and carries when the queue last delivered', () => {
    const component = createComponent({ syncLatest: () => of(liveViaSqs('2026-11-07T08:55:00Z')) });

    component.ngOnInit();

    expect(component.isSalesLiveViaSqs).toBe(true);
    expect(component.lastSqsMessageReceivedAtUtc).toBe('2026-11-07T08:55:00Z');
    // And never an age: nothing was synchronized, so there is no instant to claim one from.
    expect(component.salesSyncedAtUtc).toBeNull();
    expect(component.salesSyncedLabel).toBeNull();
    // Not a failure and not the run limit either.
    expect(component.isSalesSyncFailed).toBe(false);
    expect(component.isSalesSyncRecentlyRefreshed).toBe(false);
  });

  it('still loads the persisted Sites and Machines for a live business', () => {
    const component = createComponent({ syncLatest: () => of(liveViaSqs(null)) });

    component.ngOnInit();

    expect(component.machines).toEqual([MACHINE]);
    expect(component.sites).toEqual([SITE]);
  });

  it('stops claiming the sales are live once an answer says they are not', () => {
    let answer: NayaxSalesSyncResult = liveViaSqs('2026-11-07T08:55:00Z');
    const component = createComponent({ syncLatest: () => of(answer) });

    component.ngOnInit();
    expect(component.isSalesLiveViaSqs).toBe(true);

    // The reader stopped polling, so the next load syncs: the live claim and its instant go with it.
    answer = RAN;
    component.refreshSales();

    expect(component.isSalesLiveViaSqs).toBe(false);
    expect(component.lastSqsMessageReceivedAtUtc).toBeNull();
    expect(component.salesSyncedLabel).toBe('Sales synced just now');
  });

  it('renders the live line with the last sale in the business wall-clock time', async () => {
    const host = await renderDashboard({ syncLatest: () => of(liveViaSqs('2026-11-07T08:55:00Z')) });

    const line = host.querySelector('[data-testid="sales-live-from-nayax"]');
    expect(line).not.toBeNull();
    // 08:55 UTC is 19:55 on 07/11/2026 in Sydney (AEDT, UTC+11).
    expect(line?.textContent).toContain('Live from Nayax · last sale received');
    expect(line?.textContent).toContain('07/11/2026');
    expect(line?.textContent).toContain('07:55 pm');

    // The age label is not rendered beside it, and no notice is shown.
    expect(host.querySelector('[data-testid="sales-synced-at"]')).toBeNull();
    expect(host.textContent).not.toContain('Latest Nayax sales could not be synchronized.');
  });

  it('renders the live line for a queue that has delivered nothing yet', async () => {
    const host = await renderDashboard({ syncLatest: () => of(liveViaSqs(null)) });

    const line = host.querySelector('[data-testid="sales-live-from-nayax"]');
    expect(line?.textContent).toContain('Live from Nayax · no sales received yet');
    expect(line?.textContent).not.toContain('last sale received');
  });

  it('shows today wording for a business that is not live', async () => {
    const host = await renderDashboard({ syncLatest: () => of(recentlySynced(minutesAgo(2))) });

    expect(host.querySelector('[data-testid="sales-live-from-nayax"]')).toBeNull();
    expect(host.textContent).toContain('Sales synced 2 min ago');
  });

  it('still offers Refresh to a live business, and forces the run', async () => {
    const syncLatest = jest.fn((_force?: boolean) => of(liveViaSqs(null)));
    const host = await renderDashboard({ syncLatest });

    expect(refreshButton(host)).not.toBeNull();
    refreshButton(host)?.click();

    expect(syncLatest).toHaveBeenLastCalledWith(true);
  });
});
