import { HttpErrorResponse } from '@angular/common/http';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { Subject, of, throwError } from 'rxjs';
import { ProductReorderSettingsBulkComponent } from './product-reorder-settings-bulk.component';
import { ProductService } from '../../../services/product.service';
import { ProductReorderSettingsBulkApplied } from '../../../models/models';
import { BulkReorderSettingsCandidate } from './bulk-reorder-settings';

/** Taken from an element, like `product-gst-rule-bulk.component.spec.ts`, so it works with jsdom's `<dialog>`. */
const dialogPrototype = Object.getPrototypeOf(document.createElement('dialog')) as HTMLDialogElement;

function candidate(overrides: Partial<BulkReorderSettingsCandidate> = {}): BulkReorderSettingsCandidate {
  return { productId: 1, name: 'Cola', lowStockThreshold: 5, restockTo: 20, ...overrides };
}

function conflictOf(message: string, conflicts: { productId: number; lowStockThreshold: number; restockTo: number }[]): HttpErrorResponse {
  return new HttpErrorResponse({ status: 409, error: { message, conflicts } });
}

function refusalOf(message: string, refusedItems: { productId: number; message: string }[]): HttpErrorResponse {
  return new HttpErrorResponse({ status: 400, error: { message, refusedItems } });
}

describe('ProductReorderSettingsBulkComponent (issue #1407)', () => {
  let setBulkReorderSettings: jest.Mock;

  beforeEach(() => {
    jest.spyOn(dialogPrototype, 'showModal').mockImplementation(() => undefined);
    jest.spyOn(dialogPrototype, 'close').mockImplementation(() => undefined);
    setBulkReorderSettings = jest.fn(() => of<ProductReorderSettingsBulkApplied>({ changedCount: 1 }));
  });

  afterEach(() => {
    jest.restoreAllMocks();
    TestBed.resetTestingModule();
  });

  async function render(candidates: BulkReorderSettingsCandidate[], open = true) {
    await TestBed.configureTestingModule({
      imports: [ProductReorderSettingsBulkComponent],
      providers: [{ provide: ProductService, useValue: { setBulkReorderSettings } }]
    }).compileComponents();

    const fixture: ComponentFixture<ProductReorderSettingsBulkComponent> =
      TestBed.createComponent(ProductReorderSettingsBulkComponent);
    const applied: number[] = [];
    const closed: number[] = [];
    fixture.componentInstance.applied.subscribe((count) => applied.push(count));
    fixture.componentInstance.closed.subscribe(() => closed.push(1));

    fixture.componentRef.setInput('candidates', candidates);
    const setOpen = (value: boolean) => {
      fixture.componentRef.setInput('open', value);
      fixture.detectChanges();
    };
    setOpen(open);

    const host = fixture.nativeElement as HTMLElement;
    const button = (text: string) =>
      Array.from(host.querySelectorAll<HTMLButtonElement>('button')).find(
        (candidateButton) => candidateButton.textContent?.trim() === text
      );
    const click = (text: string) => {
      button(text)!.click();
      fixture.detectChanges();
    };
    const rowInput = (name: string, field: 'threshold' | 'restockTo'): HTMLInputElement => {
      const label = field === 'threshold' ? `Proposed Low Stock Threshold for ${name}` : `Proposed Restock To for ${name}`;
      return host.querySelector<HTMLInputElement>(`input[aria-label="${label}"]`)!;
    };
    const setRowValue = (name: string, field: 'threshold' | 'restockTo', value: string) => {
      const input = rowInput(name, field);
      input.value = value;
      input.dispatchEvent(new Event('input'));
      fixture.detectChanges();
    };
    const rowCheckbox = (name: string): HTMLInputElement =>
      host.querySelector<HTMLInputElement>(`input[aria-label="Include ${name} in this change"]`)!;
    const toggleRowIncluded = (name: string) => {
      rowCheckbox(name).click();
      fixture.detectChanges();
    };
    const applyCommon = (threshold: string | null, restockTo: string | null) => {
      const thresholdInput = host.querySelector<HTMLInputElement>('[data-testid="bulk-reorder-common-threshold"]')!;
      const restockToInput = host.querySelector<HTMLInputElement>('[data-testid="bulk-reorder-common-restock-to"]')!;
      if (threshold !== null) {
        thresholdInput.value = threshold;
        thresholdInput.dispatchEvent(new Event('input'));
      }
      if (restockTo !== null) {
        restockToInput.value = restockTo;
        restockToInput.dispatchEvent(new Event('input'));
      }
      fixture.detectChanges();
      host.querySelector<HTMLButtonElement>('[data-testid="bulk-reorder-apply-common"]')!.click();
      fixture.detectChanges();
    };
    const text = () => host.textContent ?? '';
    const dialog = () => host.querySelector<HTMLDialogElement>('dialog')!;

    return { fixture, host, dialog, button, click, setOpen, rowInput, setRowValue, toggleRowIncluded, applyCommon, text, applied, closed };
  }

  it('renders nothing and reads no candidate until it is opened', async () => {
    const { host } = await render([candidate()], false);

    expect(host.querySelector('dialog')).toBeNull();
  });

  it('opens as a real modal listing every selected product with its current settings', async () => {
    const { host, rowInput } = await render([
      candidate({ productId: 1, name: 'Cola', lowStockThreshold: 5, restockTo: 20 }),
      candidate({ productId: 2, name: 'Chips', lowStockThreshold: 3, restockTo: 12 })
    ]);

    expect(dialogPrototype.showModal).toHaveBeenCalled();
    expect(host.textContent).toContain('Cola');
    expect(host.textContent).toContain('Chips');
    expect(rowInput('Cola', 'threshold').value).toBe('5');
    expect(rowInput('Cola', 'restockTo').value).toBe('20');
  });

  it('reports no product will change until a proposed value is edited', async () => {
    const { text, button } = await render([candidate()]);

    expect(text()).toContain('0 products will change');
    expect(button('Apply changes')!.disabled).toBe(true);
  });

  it('counts a row as changing only once its proposed value differs from its current one', async () => {
    const { setRowValue, text, button } = await render([candidate({ name: 'Cola' })]);

    setRowValue('Cola', 'threshold', '9');

    expect(text()).toContain('1 product will change');
    expect(button('Apply changes')!.disabled).toBe(false);
  });

  it('shows a row error for a blank cell rather than reading it as zero', async () => {
    const { setRowValue, text } = await render([candidate({ name: 'Cola' })]);

    setRowValue('Cola', 'threshold', '');

    expect(text()).toContain('Low Stock Threshold and Restock To are required.');
  });

  it('shows a row error for a negative value and for Restock To below the threshold', async () => {
    const { setRowValue, text } = await render([candidate({ name: 'Cola', lowStockThreshold: 5, restockTo: 20 })]);

    setRowValue('Cola', 'threshold', '-1');
    expect(text()).toContain('Low Stock Threshold cannot be negative.');

    setRowValue('Cola', 'threshold', '30');
    expect(text()).toContain('Restock To must be greater than or equal to the Low Stock Threshold.');
  });

  it('excludes a deselected row from the changing count and from what Apply changes submits', async () => {
    const { setRowValue, toggleRowIncluded, text, click } = await render([
      candidate({ productId: 1, name: 'Cola', lowStockThreshold: 5, restockTo: 20 })
    ]);

    setRowValue('Cola', 'threshold', '9');
    expect(text()).toContain('1 product will change');

    toggleRowIncluded('Cola');

    expect(text()).toContain('0 products will change');
    click('Apply changes');
    expect(text()).not.toContain('Apply changes to');
  });

  it('applies a common value to every included row, leaving a blank common field untouched', async () => {
    const { rowInput, applyCommon } = await render([
      candidate({ productId: 1, name: 'Cola', lowStockThreshold: 5, restockTo: 20 }),
      candidate({ productId: 2, name: 'Chips', lowStockThreshold: 3, restockTo: 12 })
    ]);

    applyCommon('10', null);

    expect(rowInput('Cola', 'threshold').value).toBe('10');
    expect(rowInput('Chips', 'threshold').value).toBe('10');
    // Restock To was left blank in the common field, so each row keeps its own value.
    expect(rowInput('Cola', 'restockTo').value).toBe('20');
    expect(rowInput('Chips', 'restockTo').value).toBe('12');
  });

  it('never applies a common value to a row the operator deselected', async () => {
    const { toggleRowIncluded, rowInput, applyCommon } = await render([
      candidate({ productId: 1, name: 'Cola', lowStockThreshold: 5 })
    ]);

    toggleRowIncluded('Cola');
    applyCommon('99', '99');

    expect(rowInput('Cola', 'threshold').value).toBe('5');
  });

  it('previews the change, requires a confirmation, and submits the expected values the operator saw', async () => {
    const { setRowValue, click, text, applied, closed } = await render([
      candidate({ productId: 42, name: 'Cola', lowStockThreshold: 5, restockTo: 20 })
    ]);

    setRowValue('Cola', 'threshold', '9');
    click('Apply changes');

    expect(text()).toContain('Apply changes to 1 product?');
    expect(setBulkReorderSettings).not.toHaveBeenCalled();

    click('Confirm');

    expect(setBulkReorderSettings).toHaveBeenCalledWith([
      { productId: 42, expectedLowStockThreshold: 5, expectedRestockTo: 20, lowStockThreshold: 9, restockTo: 20 }
    ]);
    expect(applied).toEqual([1]);
    expect(closed).toEqual([1]);
  });

  it('writes nothing and reports closed when the confirmation is cancelled', async () => {
    const { setRowValue, click, applied, closed } = await render([candidate({ name: 'Cola' })]);

    setRowValue('Cola', 'threshold', '9');
    click('Apply changes');
    click('Cancel');

    expect(setBulkReorderSettings).not.toHaveBeenCalled();
    expect(applied).toEqual([]);
    expect(closed).toEqual([1]);
  });

  it('refuses a second submission while one is in flight', async () => {
    const pending = new Subject<ProductReorderSettingsBulkApplied>();
    setBulkReorderSettings = jest.fn(() => pending.asObservable());
    const { setRowValue, click, button } = await render([candidate({ name: 'Cola' })]);

    setRowValue('Cola', 'threshold', '9');
    click('Apply changes');
    click('Confirm');
    button('Applying...')!.click();

    expect(setBulkReorderSettings).toHaveBeenCalledTimes(1);
    expect(button('Applying...')!.disabled).toBe(true);
  });

  it('on a 409 keeps the draft, marks the conflicting row with its new current values, and returns to the edit step', async () => {
    setBulkReorderSettings = jest.fn(() =>
      throwError(() => conflictOf('The reorder settings of the products listed changed since they were read.', [
        { productId: 42, lowStockThreshold: 7, restockTo: 25 }
      ]))
    );
    const { setRowValue, click, text, rowInput, applied, closed } = await render([
      candidate({ productId: 42, name: 'Cola', lowStockThreshold: 5, restockTo: 20 })
    ]);

    setRowValue('Cola', 'threshold', '9');
    click('Apply changes');
    click('Confirm');

    expect(text()).toContain('The reorder settings of the products listed changed since they were read.');
    expect(text()).toContain('Review before applying again');
    // The draft is kept: the operator's typed 9 is still on screen.
    expect(rowInput('Cola', 'threshold').value).toBe('9');
    expect(text()).not.toContain('Apply changes to');
    expect(applied).toEqual([]);
    expect(closed).toEqual([]);
  });

  it('on a 400 keeps the draft and marks a refused row with the server\'s own sentence', async () => {
    setBulkReorderSettings = jest.fn(() =>
      throwError(() => refusalOf('No reorder settings were changed.', [
        { productId: 42, message: 'This product is not one of this business\'s products that reorder settings can be changed for.' }
      ]))
    );
    const { setRowValue, click, text } = await render([candidate({ productId: 42, name: 'Cola', lowStockThreshold: 5 })]);

    setRowValue('Cola', 'threshold', '9');
    click('Apply changes');
    click('Confirm');

    expect(text()).toContain('This product is not one of this business\'s products that reorder settings can be changed for.');
  });

  it('shows the server message and keeps the draft for any other failure', async () => {
    setBulkReorderSettings = jest.fn(() => throwError(() => new HttpErrorResponse({ status: 500 })));
    const { setRowValue, click, text, rowInput, applied, closed } = await render([candidate({ name: 'Cola', lowStockThreshold: 5 })]);

    setRowValue('Cola', 'threshold', '9');
    click('Apply changes');
    click('Confirm');

    expect(text()).toContain('Failed to change those reorder settings. Nothing was changed; try again.');
    expect(rowInput('Cola', 'threshold').value).toBe('9');
    expect(applied).toEqual([]);
    expect(closed).toEqual([]);
  });

  it('starts over with no edit carried across a close and reopen', async () => {
    const { setRowValue, setOpen, fixture } = await render([candidate({ productId: 1, name: 'Cola', lowStockThreshold: 5 })]);

    setRowValue('Cola', 'threshold', '9');
    setOpen(false);
    setOpen(true);

    expect(fixture.componentInstance.rows[0].proposedLowStockThreshold).toBe(5);
    expect(fixture.componentInstance.step).toBe('edit');
  });

  it("answers the browser's own close request (Escape) as Cancel, without writing anything", async () => {
    const { dialog, setRowValue, applied, closed } = await render([candidate({ name: 'Cola' })]);

    setRowValue('Cola', 'threshold', '9');
    const escape = new Event('cancel', { cancelable: true });
    dialog().dispatchEvent(escape);

    // The dialog answers the close request itself - the page withdraws it through `closed` - rather
    // than letting the browser close the element behind Angular's back.
    expect(escape.defaultPrevented).toBe(true);
    expect(setBulkReorderSettings).not.toHaveBeenCalled();
    expect(applied).toEqual([]);
    expect(closed).toEqual([1]);
  });

  it('answers Escape at the confirmation step as Cancel too, so only Confirm ever writes', async () => {
    const { dialog, setRowValue, click, text, applied, closed } = await render([candidate({ name: 'Cola' })]);

    setRowValue('Cola', 'threshold', '9');
    click('Apply changes');
    // The explicit review step is still what Apply changes reaches, and it writes nothing by itself.
    expect(text()).toContain('Apply changes to 1 product?');
    expect(setBulkReorderSettings).not.toHaveBeenCalled();

    dialog().dispatchEvent(new Event('cancel', { cancelable: true }));

    expect(setBulkReorderSettings).not.toHaveBeenCalled();
    expect(applied).toEqual([]);
    expect(closed).toEqual([1]);
  });

  it('ignores Escape while a write is in flight, neither dismissing the dialog nor repeating the request', async () => {
    const pending = new Subject<ProductReorderSettingsBulkApplied>();
    setBulkReorderSettings = jest.fn(() => pending.asObservable());
    const { fixture, host, dialog, setRowValue, click, applied, closed } = await render([candidate({ name: 'Cola' })]);

    setRowValue('Cola', 'threshold', '9');
    click('Apply changes');
    click('Confirm');

    const escape = new Event('cancel', { cancelable: true });
    dialog().dispatchEvent(escape);
    fixture.detectChanges();

    expect(escape.defaultPrevented).toBe(true);
    expect(setBulkReorderSettings).toHaveBeenCalledTimes(1);
    expect(closed).toEqual([]);
    expect(host.querySelector('dialog')).not.toBeNull();

    // The write that was already running still finishes, and is reported exactly once.
    pending.next({ changedCount: 1 });
    pending.complete();
    fixture.detectChanges();

    expect(applied).toEqual([1]);
    expect(closed).toEqual([1]);
  });

  it('moves focus into the dialog, onto the first common field, when it opens', async () => {
    const { host } = await render([candidate()]);
    await Promise.resolve();

    expect(document.activeElement).toBe(host.querySelector('[data-testid="bulk-reorder-common-threshold"]'));
  });

  it('labels the dialog by its own heading', async () => {
    const { host } = await render([candidate()]);

    const dialog = host.querySelector('dialog') as HTMLDialogElement;
    const headingId = dialog.getAttribute('aria-labelledby');
    expect(headingId).toBeTruthy();
    expect(host.querySelector(`#${headingId}`)?.textContent).toBeTruthy();
  });
});

describe('ProductReorderSettingsBulkComponent copy for AI chat (issue #1408)', () => {
  beforeEach(() => {
    jest.spyOn(dialogPrototype, 'showModal').mockImplementation(() => undefined);
    jest.spyOn(dialogPrototype, 'close').mockImplementation(() => undefined);
  });

  afterEach(() => {
    jest.restoreAllMocks();
    TestBed.resetTestingModule();
    Object.defineProperty(window.navigator, 'clipboard', { value: undefined, configurable: true });
  });

  async function render(candidates: BulkReorderSettingsCandidate[]) {
    await TestBed.configureTestingModule({
      imports: [ProductReorderSettingsBulkComponent],
      providers: [{ provide: ProductService, useValue: { setBulkReorderSettings: jest.fn() } }]
    }).compileComponents();

    const fixture: ComponentFixture<ProductReorderSettingsBulkComponent> =
      TestBed.createComponent(ProductReorderSettingsBulkComponent);
    fixture.componentRef.setInput('candidates', candidates);
    fixture.componentRef.setInput('open', true);
    fixture.detectChanges();

    const host = fixture.nativeElement as HTMLElement;
    const byTestId = <T extends Element = HTMLElement>(testId: string): T | null => host.querySelector<T>(`[data-testid="${testId}"]`);
    const click = (testId: string) => {
      byTestId<HTMLButtonElement>(testId)!.click();
      fixture.detectChanges();
    };

    return { fixture, host, byTestId, click };
  }

  it('copies the current reorder settings to the clipboard and shows no fallback on success', async () => {
    const writeText = jest.fn(() => Promise.resolve());
    Object.defineProperty(window.navigator, 'clipboard', { value: { writeText }, configurable: true });
    const { byTestId, click } = await render([candidate({ productId: 1, name: 'Cola', lowStockThreshold: 5, restockTo: 20 })]);

    click('bulk-reorder-copy-ai-chat');
    await Promise.resolve();

    expect(writeText).toHaveBeenCalledWith(expect.stringContaining('1\tCola\t5\t20'));
    expect(byTestId('bulk-reorder-copy-fallback')).toBeNull();
  });

  it('shows the same text in a selectable fallback box when the clipboard write is refused', async () => {
    const writeText = jest.fn(() => Promise.reject(new Error('refused')));
    Object.defineProperty(window.navigator, 'clipboard', { value: { writeText }, configurable: true });
    const { fixture, byTestId, click } = await render([candidate({ productId: 1, name: 'Cola', lowStockThreshold: 5, restockTo: 20 })]);

    click('bulk-reorder-copy-ai-chat');
    await Promise.resolve();
    await Promise.resolve();
    fixture.detectChanges();

    const fallback = byTestId<HTMLTextAreaElement>('bulk-reorder-copy-fallback-field');
    expect(fallback?.value).toContain('1\tCola\t5\t20');
  });

  it('shows the fallback box with no clipboard at all, and Select all selects its text', async () => {
    const { fixture, byTestId, click } = await render([candidate({ productId: 1, name: 'Cola' })]);

    click('bulk-reorder-copy-ai-chat');
    fixture.detectChanges();

    const field = byTestId<HTMLTextAreaElement>('bulk-reorder-copy-fallback-field')!;
    const select = jest.spyOn(field, 'select');
    click('bulk-reorder-copy-select-all');

    expect(select).toHaveBeenCalled();
  });

  it('reads the clipboard for Paste recommendations and fills the proposed values of a matching row', async () => {
    const readText = jest.fn(() => Promise.resolve('1\tCola\t8\t25'));
    Object.defineProperty(window.navigator, 'clipboard', { value: { readText }, configurable: true });
    const { fixture, click } = await render([candidate({ productId: 1, name: 'Cola', lowStockThreshold: 5, restockTo: 20 })]);

    click('bulk-reorder-paste-recommendations');
    await Promise.resolve();
    fixture.detectChanges();

    expect(fixture.componentInstance.rows[0].proposedLowStockThreshold).toBe(8);
    expect(fixture.componentInstance.rows[0].proposedRestockTo).toBe(25);
  });

  it('shows a paste fallback box with no clipboard at all, and Use this text parses the typed text', async () => {
    const { fixture, byTestId, click } = await render([
      candidate({ productId: 1, name: 'Cola', lowStockThreshold: 5, restockTo: 20 })
    ]);

    click('bulk-reorder-paste-recommendations');
    const field = byTestId<HTMLTextAreaElement>('bulk-reorder-paste-fallback-field')!;
    field.value = '1\tCola\t8\t25';
    field.dispatchEvent(new Event('input'));
    fixture.detectChanges();
    click('bulk-reorder-paste-fallback-use');

    expect(fixture.componentInstance.rows[0].proposedLowStockThreshold).toBe(8);
    expect(byTestId('bulk-reorder-paste-fallback')).toBeNull();
  });

  it('shows a paste fallback box when reading the clipboard is refused', async () => {
    const readText = jest.fn(() => Promise.reject(new Error('refused')));
    Object.defineProperty(window.navigator, 'clipboard', { value: { readText }, configurable: true });
    const { byTestId, click } = await render([candidate({ productId: 1, name: 'Cola' })]);

    click('bulk-reorder-paste-recommendations');
    await Promise.resolve();

    expect(byTestId('bulk-reorder-paste-fallback')).not.toBeNull();
  });

  it('reports a pasted row error without changing any row', async () => {
    const readText = jest.fn(() => Promise.resolve('1\tCola\t8'));
    Object.defineProperty(window.navigator, 'clipboard', { value: { readText }, configurable: true });
    const { fixture, host, click } = await render([candidate({ productId: 1, name: 'Cola', lowStockThreshold: 5, restockTo: 20 })]);

    click('bulk-reorder-paste-recommendations');
    await Promise.resolve();
    fixture.detectChanges();

    expect(host.querySelector('[data-testid="bulk-reorder-paste-row-error"]')?.textContent).toContain(
      'expected four tab-separated values'
    );
    expect(fixture.componentInstance.rows[0].proposedLowStockThreshold).toBe(5);
  });

  it('holds a name-mismatched row for review and only fills it once the operator ticks to accept it', async () => {
    const readText = jest.fn(() => Promise.resolve('1\tSomething else\t8\t25'));
    Object.defineProperty(window.navigator, 'clipboard', { value: { readText }, configurable: true });
    const { fixture, host, click } = await render([candidate({ productId: 1, name: 'Cola', lowStockThreshold: 5, restockTo: 20 })]);

    click('bulk-reorder-paste-recommendations');
    await Promise.resolve();
    fixture.detectChanges();

    expect(fixture.componentInstance.rows[0].proposedLowStockThreshold).toBe(5);
    const checkbox = host.querySelector<HTMLInputElement>('[data-testid="bulk-reorder-paste-row-accept-mismatch"]')!;
    checkbox.click();
    fixture.detectChanges();

    expect(fixture.componentInstance.rows[0].proposedLowStockThreshold).toBe(8);
    expect(fixture.componentInstance.rows[0].proposedRestockTo).toBe(25);
    expect(host.querySelector('[data-testid="bulk-reorder-paste-row"]')).toBeNull();
  });

  it('never changes a row that was not named in the pasted text', async () => {
    const readText = jest.fn(() => Promise.resolve('2\tChips\t4\t15'));
    Object.defineProperty(window.navigator, 'clipboard', { value: { readText }, configurable: true });
    const { fixture, click } = await render([
      candidate({ productId: 1, name: 'Cola', lowStockThreshold: 5, restockTo: 20 }),
      candidate({ productId: 2, name: 'Chips', lowStockThreshold: 3, restockTo: 12 })
    ]);

    click('bulk-reorder-paste-recommendations');
    await Promise.resolve();
    fixture.detectChanges();

    expect(fixture.componentInstance.rows[0].proposedLowStockThreshold).toBe(5);
    expect(fixture.componentInstance.rows[1].proposedLowStockThreshold).toBe(4);
  });
});

describe('ProductReorderSettingsBulkComponent clipboard answers after the draft moved on (issue #1408)', () => {
  /** A clipboard promise the test resolves or rejects itself, after moving the dialog along. */
  function deferred<T>() {
    let resolve!: (value: T) => void;
    let reject!: (reason: unknown) => void;
    const promise = new Promise<T>((promiseResolve, promiseReject) => {
      resolve = promiseResolve;
      reject = promiseReject;
    });
    return { promise, resolve, reject };
  }

  let pendingReads: ReturnType<typeof deferred<string>>[];
  let pendingWrites: ReturnType<typeof deferred<void>>[];
  let setBulkReorderSettings: jest.Mock;

  beforeEach(() => {
    jest.spyOn(dialogPrototype, 'showModal').mockImplementation(() => undefined);
    jest.spyOn(dialogPrototype, 'close').mockImplementation(() => undefined);
    pendingReads = [];
    pendingWrites = [];
    const readText = jest.fn(() => {
      const read = deferred<string>();
      pendingReads.push(read);
      return read.promise;
    });
    const writeText = jest.fn(() => {
      const write = deferred<void>();
      pendingWrites.push(write);
      return write.promise;
    });
    Object.defineProperty(window.navigator, 'clipboard', { value: { readText, writeText }, configurable: true });
    setBulkReorderSettings = jest.fn(() => of<ProductReorderSettingsBulkApplied>({ changedCount: 1 }));
  });

  afterEach(() => {
    jest.restoreAllMocks();
    TestBed.resetTestingModule();
    Object.defineProperty(window.navigator, 'clipboard', { value: undefined, configurable: true });
  });

  async function settle(fixture: ComponentFixture<ProductReorderSettingsBulkComponent>) {
    for (let i = 0; i < 3; i++) {
      await Promise.resolve();
    }
    fixture.detectChanges();
  }

  async function render(candidates: BulkReorderSettingsCandidate[]) {
    await TestBed.configureTestingModule({
      imports: [ProductReorderSettingsBulkComponent],
      providers: [{ provide: ProductService, useValue: { setBulkReorderSettings } }]
    }).compileComponents();

    const fixture: ComponentFixture<ProductReorderSettingsBulkComponent> =
      TestBed.createComponent(ProductReorderSettingsBulkComponent);
    fixture.componentRef.setInput('candidates', candidates);
    const setOpen = (value: boolean) => {
      fixture.componentRef.setInput('open', value);
      fixture.detectChanges();
    };
    setOpen(true);

    const host = fixture.nativeElement as HTMLElement;
    const byTestId = <T extends Element = HTMLElement>(testId: string): T | null => host.querySelector<T>(`[data-testid="${testId}"]`);
    const clickTestId = (testId: string) => {
      byTestId<HTMLButtonElement>(testId)!.click();
      fixture.detectChanges();
    };
    const clickText = (label: string) => {
      Array.from(host.querySelectorAll<HTMLButtonElement>('button'))
        .find((button) => button.textContent?.trim() === label)!
        .click();
      fixture.detectChanges();
    };
    const setRowThreshold = (name: string, value: string) => {
      const input = host.querySelector<HTMLInputElement>(`input[aria-label="Proposed Low Stock Threshold for ${name}"]`)!;
      input.value = value;
      input.dispatchEvent(new Event('input'));
      fixture.detectChanges();
    };

    return { fixture, host, byTestId, clickTestId, clickText, setOpen, setRowThreshold };
  }

  const cola = () => candidate({ productId: 1, name: 'Cola', lowStockThreshold: 5, restockTo: 20 });

  it('does not change the confirmed rows when a read started on the edit step answers at the confirmation step', async () => {
    const { fixture, byTestId, clickTestId, clickText, setRowThreshold } = await render([cola()]);
    setRowThreshold('Cola', '7');
    clickTestId('bulk-reorder-paste-recommendations');

    clickText('Apply changes');
    pendingReads[0].resolve('1\tCola\t9\t40');
    await settle(fixture);

    expect(byTestId('bulk-reorder-settings-confirmation')).not.toBeNull();
    expect(fixture.componentInstance.rows[0].proposedLowStockThreshold).toBe(7);
    expect(fixture.componentInstance.rows[0].proposedRestockTo).toBe(20);

    clickText('Confirm');
    expect(setBulkReorderSettings).toHaveBeenCalledWith([
      { productId: 1, expectedLowStockThreshold: 5, expectedRestockTo: 20, lowStockThreshold: 7, restockTo: 20 }
    ]);
  });

  it('does not apply that stale read after returning to the edit step either', async () => {
    const { fixture, clickTestId, clickText, setRowThreshold } = await render([cola()]);
    setRowThreshold('Cola', '7');
    clickTestId('bulk-reorder-paste-recommendations');

    clickText('Apply changes');
    clickText('Back');
    pendingReads[0].resolve('1\tCola\t9\t40');
    await settle(fixture);

    expect(fixture.componentInstance.rows[0].proposedLowStockThreshold).toBe(7);
    expect(fixture.componentInstance.pasteRows).toEqual([]);
  });

  it('does not change the rows being saved when a read answers while the write is in flight', async () => {
    const response = new Subject<ProductReorderSettingsBulkApplied>();
    setBulkReorderSettings.mockImplementation(() => response.asObservable());
    const { fixture, clickTestId, clickText, setRowThreshold } = await render([cola()]);
    setRowThreshold('Cola', '7');
    clickTestId('bulk-reorder-paste-recommendations');
    clickText('Apply changes');
    clickText('Confirm');
    expect(fixture.componentInstance.saving).toBe(true);

    pendingReads[0].resolve('1\tCola\t9\t40');
    await settle(fixture);

    expect(fixture.componentInstance.rows[0].proposedLowStockThreshold).toBe(7);
    expect(fixture.componentInstance.pasteRows).toEqual([]);
  });

  it('keeps a read refused while saving from opening the paste fallback box', async () => {
    const response = new Subject<ProductReorderSettingsBulkApplied>();
    setBulkReorderSettings.mockImplementation(() => response.asObservable());
    const { fixture, clickTestId, clickText, setRowThreshold } = await render([cola()]);
    setRowThreshold('Cola', '7');
    clickTestId('bulk-reorder-paste-recommendations');
    clickText('Apply changes');
    clickText('Confirm');

    pendingReads[0].reject(new Error('refused'));
    await settle(fixture);

    expect(fixture.componentInstance.showPasteFallback).toBe(false);
  });

  it('does not apply a read from before a close and reopen to the fresh selection', async () => {
    const { fixture, clickTestId, setOpen } = await render([cola()]);
    clickTestId('bulk-reorder-paste-recommendations');

    setOpen(false);
    fixture.componentRef.setInput('candidates', [
      candidate({ productId: 1, name: 'Cola', lowStockThreshold: 6, restockTo: 30 }),
      candidate({ productId: 2, name: 'Chips', lowStockThreshold: 3, restockTo: 12 })
    ]);
    setOpen(true);
    pendingReads[0].resolve('1\tCola\t9\t40\n2\tWrong name\t4\t15');
    await settle(fixture);

    expect(fixture.componentInstance.rows.map((row) => [row.proposedLowStockThreshold, row.proposedRestockTo])).toEqual([
      [6, 30],
      [3, 12]
    ]);
    expect(fixture.componentInstance.pasteRows).toEqual([]);
  });

  it('applies only the newest read when two reads answer out of order', async () => {
    const { fixture, clickTestId } = await render([cola()]);
    clickTestId('bulk-reorder-paste-recommendations');
    clickTestId('bulk-reorder-paste-recommendations');

    pendingReads[1].resolve('1\tCola\t8\t25');
    await settle(fixture);
    pendingReads[0].resolve('1\tCola\t9\t40');
    await settle(fixture);

    expect(fixture.componentInstance.rows[0].proposedLowStockThreshold).toBe(8);
    expect(fixture.componentInstance.rows[0].proposedRestockTo).toBe(25);
  });

  it('lets text used from the fallback box win over a clipboard read still in flight', async () => {
    const { fixture, byTestId, clickTestId } = await render([cola()]);
    clickTestId('bulk-reorder-paste-recommendations');
    fixture.componentInstance.openPasteFallback();
    fixture.detectChanges();
    const field = byTestId<HTMLTextAreaElement>('bulk-reorder-paste-fallback-field')!;
    field.value = '1\tCola\t8\t25';
    field.dispatchEvent(new Event('input'));
    clickTestId('bulk-reorder-paste-fallback-use');

    pendingReads[0].resolve('1\tCola\t9\t40');
    await settle(fixture);

    expect(fixture.componentInstance.rows[0].proposedLowStockThreshold).toBe(8);
  });

  it('still applies a read that answers while the dialog stays on the edit step', async () => {
    const { fixture, clickTestId } = await render([cola()]);
    clickTestId('bulk-reorder-paste-recommendations');

    pendingReads[0].resolve('1\tCola\t9\t40');
    await settle(fixture);

    expect(fixture.componentInstance.rows[0].proposedLowStockThreshold).toBe(9);
    expect(fixture.componentInstance.rows[0].proposedRestockTo).toBe(40);
  });

  it('does not open the copy fallback box on a reopened dialog when an earlier write is refused late', async () => {
    const { fixture, byTestId, clickTestId, setOpen } = await render([cola()]);
    clickTestId('bulk-reorder-copy-ai-chat');

    setOpen(false);
    setOpen(true);
    pendingWrites[0].reject(new Error('refused'));
    await settle(fixture);

    expect(byTestId('bulk-reorder-copy-fallback')).toBeNull();
  });

  it('ignores a name-mismatch tick and fallback text once the dialog is no longer editing', async () => {
    const { fixture, clickText, setRowThreshold } = await render([cola()]);
    fixture.componentInstance.openPasteFallback();
    fixture.componentInstance.pasteFallbackText = '1\tSomething else\t9\t40';
    fixture.componentInstance.useFallbackPasteText();
    fixture.detectChanges();
    const mismatch = fixture.componentInstance.pasteRows[0];
    setRowThreshold('Cola', '7');
    clickText('Apply changes');

    fixture.componentInstance.acceptPasteRowNameMismatch(mismatch);
    fixture.componentInstance.pasteFallbackText = '1\tCola\t9\t40';
    fixture.componentInstance.useFallbackPasteText();

    expect(fixture.componentInstance.rows[0].proposedLowStockThreshold).toBe(7);
    expect(fixture.componentInstance.rows[0].proposedRestockTo).toBe(20);
  });
});
