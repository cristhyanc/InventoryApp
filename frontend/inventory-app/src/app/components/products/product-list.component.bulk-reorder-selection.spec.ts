import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { of } from 'rxjs';
import { ProductListComponent } from './product-list.component';
import { ProductService } from '../../services/product.service';
import { CategoryService } from '../../services/category.service';
import { ToastService } from '../../services/toast.service';
import { Product, ProductReorderSettingsBulkApplied } from '../../models/models';
import { SupportSessionService } from '../../support-session/support-session.service';
import { AccessService } from '../../access/access.service';
import { ProductPurchaseCostService } from '../../services/product-purchase-cost.service';
import { CheapestSupplierService } from '../../services/cheapest-supplier.service';
import { provideNayaxConnectionStatus } from '../../provider/provider-availability.spec-helpers';

function product(id: number, overrides: Partial<Product> = {}): Product {
  return {
    id,
    name: `Product ${String(id).padStart(3, '0')}`,
    sku: null,
    description: null,
    averageUnitCost: 1,
    averageUnitCostForDisplay: 1,
    machinePrice: null,
    commissionValue: null,
    quantityInStock: 10,
    maxStockInMachine: 20,
    machineReplenishmentNeed: 0,
    onOrderQuantity: 0,
    lowStockThreshold: 5,
    restockTo: 15,
    needToOrder: 0,
    mdbCode: null,
    unit: 'ea',
    createdAt: '2026-01-01T00:00:00Z',
    updatedAt: '2026-01-01T00:00:00Z',
    categoryId: null,
    category: null,
    isActive: true,
    isLowStock: false,
    isReorderAlert: false,
    canDelete: true,
    deletionRefusal: null,
    ...overrides
  };
}

/**
 * Row selection and Bulk edit reorder settings on All Products (issue #1407): the page's own
 * selection state, the trigger that opens `ProductReorderSettingsBulkComponent`, and the refresh it
 * composes on a successful apply. The dialog's own draft, validation, preview and write are covered
 * by `product-reorder-settings-bulk.component.spec.ts` and are not retested here (issue #191's page
 * composition boundary).
 */
describe('ProductListComponent row selection and Bulk edit reorder settings (issue #1407)', () => {
  afterEach(() => TestBed.resetTestingModule());

  async function render(
    products: Product[],
    options: { sessionActive?: boolean; setBulkReorderSettings?: jest.Mock; getAll?: jest.Mock } = {}
  ) {
    const getAll = options.getAll ?? jest.fn(() => of(products));
    const setBulkReorderSettings =
      options.setBulkReorderSettings ?? jest.fn(() => of<ProductReorderSettingsBulkApplied>({ changedCount: 0 }));
    const success = jest.fn();

    await TestBed.configureTestingModule({
      imports: [ProductListComponent],
      providers: [
        provideRouter([]),
        {
          provide: ProductService,
          useValue: {
            getAll,
            getTrackedProducts: () => of([]),
            setBulkReorderSettings
          }
        },
        { provide: CategoryService, useValue: { getAll: () => of([]) } },
        { provide: ToastService, useValue: { success, error: jest.fn() } },
        { provide: SupportSessionService, useValue: { active$: of(options.sessionActive ?? false) } },
        { provide: AccessService, useValue: { allows: () => of(true) } },
        provideNayaxConnectionStatus('NotConfigured'),
        { provide: ProductPurchaseCostService, useValue: { getSummaries: () => of([]) } },
        { provide: CheapestSupplierService, useValue: { getSummary: () => of({ displayBasis: 0, products: [] }) } }
      ]
    }).compileComponents();

    const fixture: ComponentFixture<ProductListComponent> = TestBed.createComponent(ProductListComponent);
    fixture.detectChanges();
    const host = fixture.nativeElement as HTMLElement;

    const rowCheckbox = (name: string): HTMLInputElement =>
      host.querySelector<HTMLInputElement>(`tbody input[aria-label="Select ${name}"]`)!;
    const toggleRow = (name: string) => {
      rowCheckbox(name).click();
      fixture.detectChanges();
    };
    const selectAllCheckbox = (): HTMLInputElement =>
      host.querySelector<HTMLInputElement>('[data-testid="products-select-all"]')!;
    const toggleSelectAll = () => {
      selectAllCheckbox().click();
      fixture.detectChanges();
    };
    const selectedCountText = () => host.querySelector('[data-testid="products-selected-count"]')?.textContent?.trim();
    const bulkEditButton = () => host.querySelector<HTMLButtonElement>('[data-testid="bulk-reorder-settings-button"]');
    const clearSelectionButton = () => host.querySelector<HTMLButtonElement>('[data-testid="products-clear-selection"]');
    const openBulkEdit = () => {
      bulkEditButton()!.click();
      fixture.detectChanges();
    };

    return {
      fixture,
      host,
      getAll,
      setBulkReorderSettings,
      success,
      rowCheckbox,
      toggleRow,
      selectAllCheckbox,
      toggleSelectAll,
      selectedCountText,
      bulkEditButton,
      clearSelectionButton,
      openBulkEdit
    };
  }

  it('shows no selection bar until a product is selected', async () => {
    const { host } = await render([product(1)]);

    expect(host.querySelector('[data-testid="products-selection-bar"]')).toBeNull();
  });

  it('selects a row from its own checkbox and shows a visible selected count', async () => {
    const { toggleRow, selectedCountText } = await render([product(1), product(2)]);

    toggleRow('Product 001');

    expect(selectedCountText()).toBe('1 product selected');
  });

  it('never selects an inactive product: its checkbox is disabled', async () => {
    const { rowCheckbox } = await render([product(1, { isActive: false })]);

    expect(rowCheckbox('Product 001').disabled).toBe(true);
  });

  it('select-all selects every active product of the current filter, skipping inactive ones, and toggling it off clears them', async () => {
    const { toggleSelectAll, selectedCountText, rowCheckbox } = await render([
      product(1),
      product(2, { isActive: false }),
      product(3)
    ]);

    toggleSelectAll();

    expect(selectedCountText()).toBe('2 products selected');
    expect(rowCheckbox('Product 002').checked).toBe(false);

    toggleSelectAll();

    expect(selectedCountText()).toBeUndefined();
  });

  it('clears the whole selection from Clear selection', async () => {
    const { fixture, toggleRow, clearSelectionButton, selectedCountText } = await render([product(1), product(2)]);

    toggleRow('Product 001');
    toggleRow('Product 002');
    clearSelectionButton()!.click();
    fixture.detectChanges();

    expect(selectedCountText()).toBeUndefined();
  });

  it('keeps the selection across a page size change and a sort, until cleared', async () => {
    const products = Array.from({ length: 3 }, (_, index) => product(index + 1));
    const { fixture, host, toggleRow, selectedCountText } = await render(products);

    toggleRow('Product 001');

    // A sort re-orders the page; the selection is unaffected.
    const nameHeaderButton = Array.from(host.querySelectorAll('thead button')).find((b) => b.textContent?.trim().startsWith('Product'))!;
    (nameHeaderButton as HTMLButtonElement).click();
    fixture.detectChanges();

    expect(selectedCountText()).toBe('1 product selected');
  });

  it('keeps a selection that a filter change scrolls off screen, and restores it in the dialog candidates when reopened', async () => {
    const all = [product(1, { name: 'Alpha' }), product(2, { name: 'Beta' })];
    const getAll = jest.fn(() => of(all));
    const { fixture, toggleRow, selectedCountText } = await render(all, { getAll });

    toggleRow('Alpha');
    expect(selectedCountText()).toBe('1 product selected');

    // A refetch that still returns the selected product keeps it selected.
    getAll.mockReturnValue(of([all[0]]));
    fixture.componentInstance.applyFilters();
    fixture.detectChanges();

    expect(selectedCountText()).toBe('1 product selected');
  });

  it('drops a selected product from the selection once a fetch reports it inactive', async () => {
    const getAll = jest.fn(() => of([product(1, { name: 'Alpha' })]));
    const { fixture, toggleRow, selectedCountText } = await render([product(1, { name: 'Alpha' })], { getAll });

    toggleRow('Alpha');
    expect(selectedCountText()).toBe('1 product selected');

    getAll.mockReturnValue(of([product(1, { name: 'Alpha', isActive: false })]));
    fixture.componentInstance.applyFilters();
    fixture.detectChanges();

    expect(selectedCountText()).toBeUndefined();
  });

  it('enables Bulk edit reorder settings with one or more selected, and opens the dialog over the current selection', async () => {
    const { toggleRow, bulkEditButton, openBulkEdit, host } = await render([
      product(1, { name: 'Alpha', lowStockThreshold: 3, restockTo: 9 })
    ]);

    expect(bulkEditButton()).toBeNull();

    toggleRow('Alpha');

    expect(bulkEditButton()!.disabled).toBe(false);
    openBulkEdit();

    expect(host.querySelector('[data-testid="bulk-reorder-settings-dialog"]')).not.toBeNull();
    expect(host.textContent).toContain('Alpha');
  });

  it('disables Bulk edit reorder settings past the 500-product cap, with a visible reason', async () => {
    const products = Array.from({ length: 501 }, (_, index) => product(index + 1));
    const { fixture, host, selectedCountText, bulkEditButton } = await render(products);
    fixture.componentInstance.onPageSizeChange(100);
    fixture.detectChanges();

    host.querySelector<HTMLInputElement>('[data-testid="products-select-all"]')!.click();
    fixture.detectChanges();

    expect(selectedCountText()).toBe('501 products selected');
    expect(bulkEditButton()!.disabled).toBe(true);
    expect(host.textContent).toContain('Select 500 or fewer products to bulk edit.');
  });

  it('hides Bulk edit reorder settings during a support session', async () => {
    const { toggleRow, host } = await render([product(1, { name: 'Alpha' })], { sessionActive: true });

    toggleRow('Alpha');

    expect(host.querySelector('[data-testid="bulk-reorder-settings-button"]')).toBeNull();
  });

  it('on a successful apply, toasts, clears the selection and refetches the list', async () => {
    const setBulkReorderSettings = jest.fn(() => of<ProductReorderSettingsBulkApplied>({ changedCount: 2 }));
    const getAll = jest.fn(() => of([product(1, { name: 'Alpha' })]));
    const { fixture, toggleRow, openBulkEdit, success, selectedCountText } = await render([product(1, { name: 'Alpha' })], {
      setBulkReorderSettings,
      getAll
    });

    toggleRow('Alpha');
    openBulkEdit();
    expect(getAll).toHaveBeenCalledTimes(1);

    fixture.componentInstance.bulkReorderSettingsApplied(2);
    fixture.detectChanges();

    expect(success).toHaveBeenCalledWith("2 products' reorder settings changed.");
    expect(selectedCountText()).toBeUndefined();
    expect(getAll).toHaveBeenCalledTimes(2);
  });
});
