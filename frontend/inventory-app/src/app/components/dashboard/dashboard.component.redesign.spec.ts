import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { NEVER, Observable, of, throwError } from 'rxjs';
import { AccessService } from '../../access/access.service';
import { BusinessTimeZoneService } from '../../formatting/business-time-zone.service';
import {
  DashboardSummary,
  Machine,
  MachineRestockSyncReminder,
  MachineRestockSyncReminderResponse,
  ReorderAlertListing,
  Site
} from '../../models/models';
import { BusinessSettingsService } from '../../services/business-settings.service';
import { DashboardService } from '../../services/dashboard.service';
import { MachineService } from '../../services/machine.service';
import { NayaxSaleReviewService } from '../../services/nayax-sale-review.service';
import { InventoryCostAttentionService } from '../../services/inventory-cost-attention.service';
import {
  CatalogueReviewAttentionService,
  UnimportedProviderProductAttention
} from '../../services/catalogue-review-attention.service';
import { RolePreviewService } from '../../role-preview/role-preview.service';
import { PlatformDiagnosticsAccessService } from '../../services/platform-diagnostics-access.service';
import { SalesHistoryReminderService } from '../../services/sales-history-reminder.service';
import { ProviderAvailabilityService } from '../../provider/provider-availability.service';
import { NayaxSalesSyncService } from '../../services/nayax-sales-sync.service';
import { ProductPurchaseCostService } from '../../services/product-purchase-cost.service';
import { CheapestSupplierService } from '../../services/cheapest-supplier.service';
import { ProductService } from '../../services/product.service';
import { SiteService } from '../../services/site.service';
import { SupportSessionService } from '../../support-session/support-session.service';
import { DashboardComponent } from './dashboard.component';

/**
 * The Dashboard in the owner-approved Restockroo design (issue #972): the Needs attention panel,
 * which lists only the alerts that actually apply and counts them, and the narrow-screen site and
 * machine cards, which carry the same figures and every period the desktop table shows.
 */

const SUMMARY: DashboardSummary = {
  asOfUtc: '2026-10-28T01:00:00Z',
  businessDate: '2026-10-28T00:00:00Z',
  needsRefill: {
    machinesNeedingRefill: 3,
    machinesWithEmptySelections: 2,
    machinesWithLowSelections: 3,
    emptySelectionCount: 4,
    lowSelectionCount: 23,
    machinesEvaluated: 3,
    selectionsEvaluated: 90
  },
  needsOrdering: { productsNeedingOrdering: 33, productsEvaluated: 71, mode: 'MachineAware' },
  inventory: {
    inventoryValueAtCost: 2155.49,
    isInventoryValueComplete: true,
    productsWithUnknownCost: 0,
    productCount: 71,
    unitsInStorage: 596
  }
};

const QUIET_SUMMARY: DashboardSummary = {
  ...SUMMARY,
  needsRefill: { ...SUMMARY.needsRefill, machinesNeedingRefill: 0, emptySelectionCount: 0, lowSelectionCount: 0 },
  needsOrdering: { productsNeedingOrdering: 0, productsEvaluated: 71, mode: 'MachineAware' }
};

const MACHINE: Machine = {
  machineID: 1,
  localMachineId: 501,
  machineName: 'Avenue Hotel VM',
  machineNumber: 'A1',
  todayGrossRevenue: 57.6,
  currentWeekGrossRevenue: 123.9,
  lastWeekGrossRevenue: 210,
  twoWeeksAgoGrossRevenue: 190,
  todayDirectProfit: 28.56,
  twoWeeksAgoDirectProfit: 80,
  lastWeekDirectProfit: 92.57,
  currentWeekDirectProfit: 62.66,
  previousComparableWeekGrossRevenue: 75.9,
  previousComparableWeekDirectProfit: 30,
  monthToDateGrossRevenue: 400,
  monthToDateDirectProfit: 180,
  // The baselines Today and This month are compared against (issues #1215, #1180 and #1178); the
  // same-time day figure (#1177) is still published but no longer Today's baseline.
  previousComparableDayGrossRevenue: 20,
  previousComparableMonthGrossRevenue: 320,
  previousDayGrossRevenue: 48,
  profitabilityStatus: null
};

const SITE: Site = {
  siteId: 7,
  siteName: 'Harbour Point Plaza',
  machineCount: 1,
  totalStockPercentage: 80,
  lowProductCount: 8,
  emptyProductCount: 1,
  todayRevenue: 57.6,
  currentWeekRevenue: 123.9,
  previousComparableWeekRevenue: 75.9,
  monthToDateRevenue: 400,
  previousComparableDayRevenue: 20,
  previousComparableMonthRevenue: 320,
  previousDayRevenue: 48
};

function reminder(): MachineRestockSyncReminder {
  return {
    applicable: true,
    asOfUtc: '2026-10-28T00:00:00Z',
    businessDate: '2026-10-28T00:00:00',
    overdueAfterDays: 3,
    defaultFromBusinessDate: '2026-10-25T00:00:00',
    pendingLookbackDays: 14,
    pendingFromBusinessDate: '2026-10-14T00:00:00',
    syncAvailability: 'Confirmed',
    machines: [
      {
        localMachineId: 501,
        machineName: 'Avenue Hotel VM',
        lastSuccessfulSyncAtUtc: '2026-10-20T08:00:00Z',
        lastSuccessfulSyncBusinessDate: '2026-10-20T00:00:00',
        daysSinceLastSuccessfulSync: 8,
        isFetchOverdue: true,
        knownPendingEventCount: 2,
        oldestKnownPendingEventAtUtc: '2026-10-16T08:00:00Z',
        oldestKnownPendingEventBusinessDate: '2026-10-16T00:00:00',
        hasPendingWorkBeforeDefaultFrom: true,
        hasSalesSinceLastSync: true
      }
    ]
  };
}

const NOT_APPLICABLE: MachineRestockSyncReminderResponse = { applicable: false } as MachineRestockSyncReminderResponse;

/** Nothing waiting on the import (issue #1352), which is what most of these cases arrange. */
const NOTHING_UNIMPORTED: UnimportedProviderProductAttention = {
  unimportedProductCount: 0,
  examples: []
};

interface Options {
  summary?: DashboardSummary;
  reminder?: Observable<MachineRestockSyncReminderResponse>;
  canViewFinancials?: boolean;
  machines?: Machine[];
  sites?: Site[];
  unimportedProducts?: Observable<UnimportedProviderProductAttention>;
  salesHistoryShown?: boolean;
}

async function render(options: Options = {}): Promise<{ fixture: ComponentFixture<DashboardComponent>; host: HTMLElement }> {
  const listing: ReorderAlertListing = { products: [], mode: 'MachineAware', machineNeedUnavailableReason: null };
  const financials = options.canViewFinancials ?? true;
  await TestBed.configureTestingModule({
    imports: [DashboardComponent],
    providers: [
      provideRouter([]),
      { provide: ProductService, useValue: { getLowStock: () => of(listing) } },
      {
        provide: MachineService,
        useValue: {
          getAll: () => of(options.machines ?? [MACHINE]),
          getRestockSyncReminder: () => options.reminder ?? of(NOT_APPLICABLE),
          // Issue #1122: the hourly Nayax fetch after the first read; never answering keeps the
          // reminder these cases arranged on screen.
          refreshRestockSyncReminder: () => NEVER
        }
      },
      { provide: SiteService, useValue: { getAll: () => of(options.sites ?? [SITE]) } },
      { provide: NayaxSalesSyncService, useValue: { syncLatest: () => of({ wasRecentlySynced: false, lastSyncedAtUtc: null }) } },
      { provide: NayaxSaleReviewService, useValue: { summary: () => of({ needsReviewCount: 0, notCountedCount: 0 }) } },
      { provide: InventoryCostAttentionService, useValue: { list: () => of([]) } },
      { provide: SalesHistoryReminderService, useValue: { read: () => of({ shown: options.salesHistoryShown ?? false, firstSalesImportAtUtc: null, firstSalesImportBy: null, dismissedAtUtc: null, dismissedBy: null }), dismiss: () => of(undefined) } },
      { provide: PlatformDiagnosticsAccessService, useValue: { granted$: of(false) } },
      { provide: RolePreviewService, useValue: { active$: of(false) } },
      {
        provide: CatalogueReviewAttentionService,
        useValue: { read: () => options.unimportedProducts ?? of(NOTHING_UNIMPORTED) }
      },
      { provide: ProviderAvailabilityService, useValue: { featureOffered: () => of(true) } },
      { provide: SupportSessionService, useValue: { active$: of(false) } },
      { provide: DashboardService, useValue: { getSummary: () => of(options.summary ?? SUMMARY) } },
      { provide: ProductPurchaseCostService, useValue: { getSummariesBatched: () => of([]) } },
      { provide: CheapestSupplierService, useValue: { getSummary: () => of({ displayBasis: 'ExGst', products: [] }) } },
      {
        provide: AccessService,
        useValue: { access$: of({ status: 'unread' }), allows: (capability: string) => of(capability === 'Dashboard.ViewFinancials' ? financials : true) }
      },
      { provide: BusinessSettingsService, useValue: { get: () => of(null) } },
      { provide: BusinessTimeZoneService, useValue: { timeZoneId: 'Australia/Sydney' } }
    ]
  }).compileComponents();

  const fixture = TestBed.createComponent(DashboardComponent);
  fixture.detectChanges();
  fixture.detectChanges();
  return { fixture, host: fixture.nativeElement as HTMLElement };
}

function panel(host: HTMLElement): HTMLElement {
  return host.querySelector('[data-testid="needs-attention"]') as HTMLElement;
}

function alertIds(host: HTMLElement): string[] {
  return Array.from(panel(host).querySelectorAll('[data-testid^="attention-"]'))
    .map((element) => element.getAttribute('data-testid') ?? '')
    .filter((id) => !id.startsWith('attention-open') && !id.startsWith('attention-view'));
}

describe('Dashboard Needs attention (issue #972)', () => {
  afterEach(() => TestBed.resetTestingModule());

  it('lists empty selections, machines needing refill and products needing ordering from the summary', async () => {
    const { host } = await render();

    expect(panel(host).hidden).toBe(false);
    expect(alertIds(host)).toEqual(['attention-empty-selections', 'attention-machines-need-refill', 'attention-products-need-ordering']);
    expect(panel(host).textContent).toContain('4 empty selections');
    expect(panel(host).textContent).toContain('3 machines need refill');
    expect(panel(host).textContent).toContain('33 products need ordering');
    expect(host.querySelector('[data-testid="needs-attention-count"]')?.textContent?.trim()).toBe('3 items');
  });

  it('puts the existing restock-sync reminder inside the panel and counts it', async () => {
    const { host } = await render({ reminder: of(reminder()) });
    const tile = panel(host).querySelector('[data-testid="restock-sync-reminder"]');

    expect(tile?.textContent).toContain('Restock sync pending');
    expect(tile?.textContent).toContain("Recorded refills haven't been synced yet.");
    expect(host.querySelector('[data-testid="needs-attention-count"]')?.textContent?.trim()).toBe('4 items');
    // Opening Sync Restock still starts at the oldest pending date (PR #949), from the machine's page.
    const link = tile?.querySelector<HTMLAnchorElement>('[data-testid="restock-sync-reminder-link-501"]');
    expect(link?.getAttribute('href')).toBe('/machines/501?syncRestock=open&restockFrom=2026-10-16');
    expect(link?.textContent).toContain('Open Sync Restock');
    expect(host.querySelectorAll('[data-testid="restock-sync-reminder"]')).toHaveLength(1);
  });

  it('counts only the reminder when it is the one alert that applies', async () => {
    const { host } = await render({ summary: QUIET_SUMMARY, reminder: of(reminder()) });

    expect(panel(host).hidden).toBe(false);
    expect(alertIds(host)).toEqual([]);
    expect(host.querySelector('[data-testid="needs-attention-count"]')?.textContent?.trim()).toBe('1 item');
  });

  /**
   * Issue #1352's alert is one more tile in this panel, counted once however many products it names,
   * because the badge is a count of alerts and not of the things each alert is about.
   */
  it('puts the unimported-Nayax-product alert inside the panel and counts it once', async () => {
    const { host } = await render({
      summary: QUIET_SUMMARY,
      unimportedProducts: of({
        unimportedProductCount: 3,
        examples: [
          { nayaxProductId: '901', productName: 'Monster Original' },
          { nayaxProductId: '902', productName: 'Coke Zero 600ml' },
          { nayaxProductId: '903', productName: 'Chips' }
        ]
      })
    });
    const tile = panel(host).querySelector('[data-testid="unimported-nayax-product-alert"]');

    expect(panel(host).hidden).toBe(false);
    expect(tile?.textContent).toContain("3 Nayax products are selling but aren't in your products");
    expect(tile?.querySelector('[data-testid="unimported-nayax-product-alert-link"]')?.getAttribute('href')).toBe(
      '/products/import'
    );
    expect(host.querySelector('[data-testid="needs-attention-count"]')?.textContent?.trim()).toBe('1 item');
  });

  /** Issue #1354's sales history reminder is one more tile in the panel, counted once. */
  it('puts the sales history reminder inside the panel and counts it once', async () => {
    const { host } = await render({ summary: QUIET_SUMMARY, salesHistoryShown: true });
    const tile = panel(host).querySelector('[data-testid="sales-history-reminder"]');

    expect(panel(host).hidden).toBe(false);
    expect(tile?.textContent).toContain('Import your Nayax sales history');
    expect(tile?.querySelector('[data-testid="sales-history-reminder-link"]')?.getAttribute('href')).toBe('/admin/imports');
    expect(host.querySelector('[data-testid="needs-attention-count"]')?.textContent?.trim()).toBe('1 item');
  });

  it('counts no sales history reminder while the server says it is not shown', async () => {
    const { host } = await render({ summary: QUIET_SUMMARY, salesHistoryShown: false });

    expect(panel(host).hidden).toBe(true);
    expect(panel(host).querySelector('[data-testid="sales-history-reminder"]')).toBeNull();
  });

  it('counts no unimported-product alert while every selling product is imported', async () => {
    const { host } = await render({ summary: QUIET_SUMMARY, unimportedProducts: of(NOTHING_UNIMPORTED) });

    expect(panel(host).hidden).toBe(true);
    expect(panel(host).querySelector('[data-testid="unimported-nayax-product-alert"]')).toBeNull();
  });

  it('says out loud that the reminder failed, inside the panel, rather than hiding it', async () => {
    const { host } = await render({ summary: QUIET_SUMMARY, reminder: throwError(() => new Error('down')) });

    expect(panel(host).hidden).toBe(false);
    expect(panel(host).querySelector('[data-testid="restock-sync-reminder-unavailable"]')).not.toBeNull();
  });

  it('hides the panel while nothing applies', async () => {
    const { host } = await render({ summary: QUIET_SUMMARY });

    expect(panel(host).hidden).toBe(true);
  });

  it('raises no alert from a withheld section, whose own card says it is unavailable', async () => {
    const { host } = await render({
      summary: {
        ...SUMMARY,
        needsRefill: { available: false, reason: 'SupportView' },
        needsOrdering: { available: false, reason: 'SupportView' }
      } as DashboardSummary
    });

    expect(alertIds(host)).toEqual([]);
    expect(panel(host).hidden).toBe(true);
  });

  it('offers the existing Pick List and Needs Ordering destinations, and no new action', async () => {
    const { host } = await render();

    expect(host.querySelector('[data-testid="attention-open-pick-list"]')?.getAttribute('href')).toBe('/pick-list');
    expect(host.querySelector('[data-testid="attention-view-needs-ordering"]')?.getAttribute('href')).toBe('/products/needs-ordering');
    expect(panel(host).querySelectorAll('button')).toHaveLength(0);
  });
});

/**
 * The narrow layout of the combined Site and machine performance card (issue #987, replacing the
 * two separate card lists of issue #972): the same hierarchy as expandable site cards holding
 * machine cards, with the shared period control and the same values and actions as the table.
 */
describe('Dashboard narrow-screen performance cards (issues #972 and #987)', () => {
  afterEach(() => TestBed.resetTestingModule());

  it('gives each site a card with the same figures and comparison as its table row', async () => {
    const { host } = await render();
    const card = host.querySelector('[data-testid="performance-card-group-site-7"]');

    expect(card?.textContent).toContain('Harbour Point Plaza');
    expect(card?.textContent).toContain('80% stock');
    expect(card?.textContent).toContain('8 low · 1 empty');
    expect(card?.textContent).toContain('$123.90');
    expect(card?.textContent).toContain('↑ 63.2% vs same time last week');
  });

  it('switches the machine cards and the fleet total between every period the card offers', async () => {
    const { fixture, host } = await render();
    const cards = () => host.querySelector('[data-testid="performance-cards"]') as HTMLElement;
    const periodButton = (label: string) =>
      Array.from(host.querySelectorAll<HTMLButtonElement>('[data-testid="performance-period"] button')).find(
        (button) => button.textContent?.trim() === label
      ) as HTMLButtonElement;

    expect(periodButton('This week').getAttribute('aria-pressed')).toBe('true');
    expect(cards().textContent).toContain('$123.90 sales');
    expect(cards().textContent).toContain('vs same time last week');

    // Since issue #1178 the card offers exactly these three periods, and each one names its own
    // comparison rather than borrowing or dropping the week's.
    for (const [label, sales, comparison] of [
      ['Today', '$57.60 sales', 'vs yesterday'],
      ['This month', '$400.00 sales', 'vs same time last month']
    ]) {
      periodButton(label).click();
      fixture.detectChanges();
      expect(periodButton(label).getAttribute('aria-pressed')).toBe('true');
      expect(cards().textContent).toContain(sales);
      expect(host.querySelector('[data-testid="machine-totals-card"]')?.textContent).toContain(sales);
      expect(cards().textContent).toContain(comparison);
      expect(cards().textContent).not.toContain('vs same time last week');
    }

    expect(periodButton('Last week')).toBeUndefined();
  });

  it('shows an Operator no period control, sales, profit or total', async () => {
    const { host } = await render({ canViewFinancials: false });
    const cards = host.querySelector('[data-testid="performance-cards"]') as HTMLElement;

    expect(host.querySelector('[data-testid="performance-period"]')).toBeNull();
    expect(cards.textContent).not.toContain('$');
    expect(host.querySelector('[data-testid="machine-totals-card"]')).toBeNull();
  });

  it('never presents an unknown machine figure as zero, in a card or in the total', async () => {
    const { host } = await render({
      machines: [MACHINE, { ...MACHINE, machineID: 2, localMachineId: 502, currentWeekGrossRevenue: null, currentWeekDirectProfit: null }]
    });
    const cards = host.querySelector('[data-testid="performance-cards"]') as HTMLElement;

    expect(cards.textContent).toContain('Unavailable');
    expect(host.querySelector('[data-testid="machine-totals-card"]')?.textContent).toContain('Unavailable');
    expect(cards.textContent).not.toContain('$0.00');
  });
});
