import {
  Component,
  ElementRef,
  EventEmitter,
  Input,
  OnChanges,
  Output,
  Renderer2,
  SimpleChanges,
  ViewChild
} from '@angular/core';
import { CommonModule } from '@angular/common';
import { ProductService } from '../../../services/product.service';
import {
  BulkReorderSettingsCandidate,
  BulkReorderSettingsRow,
  applyCommonValues,
  changingRowCount,
  initialBulkReorderSettingsRows,
  reorderSettingsBulkRequestItems,
  rowValidationError,
  rowWillSubmit
} from './bulk-reorder-settings';
import {
  reorderSettingsBulkConflicts,
  reorderSettingsBulkErrorMessage,
  reorderSettingsBulkRefusedItems
} from './reorder-settings-bulk-refusal';
import { ParsedPasteRow, aiChatCopyText, applyAiChatPasteRows, parseAiChatPasteText } from './reorder-settings-ai-chat';

/** Which screen the dialog is on: editing the draft, or confirming the change it would apply. */
type BulkReorderSettingsStep = 'edit' | 'confirm';

/**
 * A blank field is `null` - this rule's own error, never `0` - and an unparseable one (a bare `-`
 * while typing a negative number) is treated the same way rather than stored as `NaN`, which would
 * otherwise read as neither blank nor a number to every check in `bulk-reorder-settings.ts`.
 */
function parseOptionalNumber(raw: string): number | null {
  const trimmed = raw.trim();
  if (trimmed === '') {
    return null;
  }
  const parsed = Number(trimmed);
  return Number.isNaN(parsed) ? null : parsed;
}

/**
 * Bulk edit reorder settings (issue #1407): the dialog `ProductListComponent` opens for the products
 * it has selected, listing each one's name, current Low Stock Threshold and Restock To beside
 * editable proposed values, with a common-value fill-in and an explicit preview and confirmation
 * before anything is written through `POST api/products/reorder-settings/bulk` (issue #1406).
 *
 * <p>It is a dedicated feature component rather than markup grown inside `ProductListComponent`, per
 * the page composition boundary (docs/architecture.md § Page composition boundary) that
 * `ProductGstRuleBulkComponent` already follows: it is a distinct workflow with its own substantial
 * UI, its own two-step state and its own editing/saving/error lifecycle, and the page composes it
 * through its own selection and two outputs.</p>
 *
 * <p><strong>Every row's validation and request shape mirror the server's own rule</strong> -
 * `Inventory.Domain.Products.ProductRestockPolicy`, the same one `ProductFormComponent` (Edit
 * Product) applies - through the pure helpers in `bulk-reorder-settings.ts`, so a row this dialog
 * would submit is never one the server would refuse for its values.</p>
 *
 * <p><strong>The expected values are the whole concurrency token.</strong> Apply sends each row's own
 * `current...` values back as `expected...` - what the operator read, not a value re-read at submit
 * time - and the server re-counts inside its own transaction and answers `409` with the products
 * that moved. This dialog shows that refusal, marks exactly those rows with the values they carry
 * now, and returns to the edit step with the rest of the draft untouched, so a conflicting row is
 * reviewed rather than silently retried or allowed to overwrite a change nobody on screen saw.</p>
 *
 * <p><strong>What it never does:</strong> it reaches no sales data, no per-machine target and no
 * reorder calculation, and it changes no field `ProductFormComponent` owns - only the two reorder
 * settings `SetBulkProductReorderSettings` writes.</p>
 *
 * <p><strong>Every number field is a plain `[value]`/`(input)` binding, never `ngModel`.</strong> The
 * common-value fill-in and a `409`'s row marking both rewrite a row's proposed value from outside
 * that row's own input - exactly the case `ngModel`'s change-detection cache does not reliably
 * re-sync to the view once a control has already been written to once. A plain property binding has
 * no such cache and always reflects the current model value.</p>
 */
@Component({
  selector: 'app-product-reorder-settings-bulk',
  standalone: true,
  imports: [CommonModule],
  templateUrl: './product-reorder-settings-bulk.component.html'
})
export class ProductReorderSettingsBulkComponent implements OnChanges {
  private static instances = 0;

  /** Whether the dialog is open. The page owns that; everything from the draft to the write is this component's. */
  @Input() open = false;

  /**
   * The products the page selected, read as they stood when the dialog opened - name, current
   * threshold and current Restock To. Changing this while the dialog is already open has no effect;
   * the page keeps it open only over a fixed selection, the same way a native modal keeps the page
   * behind it inert.
   */
  @Input() candidates: readonly BulkReorderSettingsCandidate[] = [];

  /** How many products a committed write actually changed. */
  @Output() readonly applied = new EventEmitter<number>();

  /** The dialog is finished with - cancelled, or applied. The page withdraws it. */
  @Output() readonly closed = new EventEmitter<void>();

  step: BulkReorderSettingsStep = 'edit';
  rows: BulkReorderSettingsRow[] = [];

  /** The common-value fields: `null` is blank, which leaves every row's own value as it is. */
  commonLowStockThreshold: number | null = null;
  commonRestockTo: number | null = null;

  saving = false;
  error = '';

  /**
   * Copy for AI chat / Paste recommendations (issue #1408): a text round trip over the current
   * rows, so an operator can ask any chat or spreadsheet for recommendations without Restockroo
   * calling an AI service itself. `copyFallbackText`/`showCopyFallback` and `pasteFallbackText`/
   * `showPasteFallback` are shown only once the Clipboard API is missing or refuses the request -
   * never on first try, and never instead of it.
   */
  showCopyFallback = false;
  copyFallbackText = '';
  showPasteFallback = false;
  pasteFallbackText = '';
  pasteRows: ParsedPasteRow[] = [];

  /**
   * Which clipboard operation may still write to this dialog. A clipboard promise resolves whenever
   * the browser answers - possibly after the operator moved to the confirmation step, while the
   * write is saving, or after the dialog was closed and reopened over another selection - so each
   * call takes a new generation and its callback does nothing unless that generation is still the
   * current one. Leaving the edit step, closing or reopening the dialog all start a new generation,
   * which withdraws every read or write still in flight, and a later Paste recommendations withdraws
   * an earlier one, so only the newest read can ever fill in rows.
   */
  private clipboardGeneration = 0;

  readonly titleId = `bulk-reorder-settings-title-${++ProductReorderSettingsBulkComponent.instances}`;

  @ViewChild('firstField') private readonly firstField?: ElementRef<HTMLInputElement>;
  @ViewChild('copyFallbackField') private readonly copyFallbackField?: ElementRef<HTMLTextAreaElement>;

  private panel?: HTMLDialogElement;
  private readonly panelListeners: (() => void)[] = [];

  constructor(
    private readonly productService: ProductService,
    private readonly renderer: Renderer2
  ) {}

  ngOnChanges(changes: SimpleChanges): void {
    if (!changes['open']) {
      return;
    }

    // Opening starts a fresh draft every time: a previous edit, step or failure describes a
    // selection this question has since been withdrawn and reopened for, not the one on screen now.
    this.reset();
    if (this.open) {
      this.rows = initialBulkReorderSettingsRows(this.candidates);
    }
  }

  @ViewChild('dialogPanel')
  private set dialogPanel(panel: ElementRef<HTMLDialogElement> | undefined) {
    if (panel === undefined) {
      this.closePanel();
      return;
    }

    this.openAsModal(panel.nativeElement);
  }

  /** "N products will change" - exactly the rows the next Apply changes would submit. */
  get changingCount(): number {
    return changingRowCount(this.rows);
  }

  get canApplyCommonValues(): boolean {
    return (
      (this.commonLowStockThreshold !== null || this.commonRestockTo !== null) &&
      this.rows.some((row) => row.included) &&
      !this.saving
    );
  }

  applyCommon(): void {
    if (!this.canApplyCommonValues) {
      return;
    }

    this.rows = applyCommonValues(this.rows, this.commonLowStockThreshold, this.commonRestockTo);
  }

  rowError(row: BulkReorderSettingsRow): string | null {
    return rowValidationError(row);
  }

  rowWillChange(row: BulkReorderSettingsRow): boolean {
    return rowWillSubmit(row);
  }

  toggleRowIncluded(row: BulkReorderSettingsRow): void {
    row.included = !row.included;
  }

  onCommonLowStockThresholdChange(raw: string): void {
    this.commonLowStockThreshold = parseOptionalNumber(raw);
  }

  onCommonRestockToChange(raw: string): void {
    this.commonRestockTo = parseOptionalNumber(raw);
  }

  onProposedLowStockThresholdChange(row: BulkReorderSettingsRow, raw: string): void {
    row.proposedLowStockThreshold = parseOptionalNumber(raw);
    row.serverMessage = null;
  }

  onProposedRestockToChange(row: BulkReorderSettingsRow, raw: string): void {
    row.proposedRestockTo = parseOptionalNumber(raw);
    row.serverMessage = null;
  }

  /**
   * Puts the current reorder settings on the clipboard, and leaves the same text in a read-only,
   * selectable box when the Clipboard API is missing or the write is refused - never both at once.
   */
  copyForAiChat(): void {
    if (!this.isEditingDraft) {
      return;
    }

    const text = aiChatCopyText(this.rows);
    this.copyFallbackText = text;

    const clipboard = navigator.clipboard;
    if (!clipboard?.writeText) {
      this.showCopyFallback = true;
      return;
    }

    const generation = this.startClipboardOperation();
    clipboard.writeText(text).then(
      () => {
        if (this.isCurrentClipboardOperation(generation)) {
          this.showCopyFallback = false;
        }
      },
      () => {
        if (this.isCurrentClipboardOperation(generation)) {
          this.showCopyFallback = true;
        }
      }
    );
  }

  selectCopyFallbackText(): void {
    this.copyFallbackField?.nativeElement.select();
  }

  dismissCopyFallback(): void {
    this.showCopyFallback = false;
  }

  /**
   * Reads the clipboard for a pasted recommendation, falling back to a text box the operator can
   * paste into by hand when the Clipboard API is missing or the read is refused.
   */
  pasteRecommendations(): void {
    if (!this.isEditingDraft) {
      return;
    }

    const clipboard = navigator.clipboard;
    if (!clipboard?.readText) {
      this.openPasteFallback();
      return;
    }

    // Read against the generation this click started: the answer is applied only while it is still
    // the newest clipboard operation of this same open, editing dialog (see `clipboardGeneration`).
    const generation = this.startClipboardOperation();
    clipboard.readText().then(
      (text) => {
        if (this.isCurrentClipboardOperation(generation)) {
          this.handlePastedText(text);
        }
      },
      () => {
        if (this.isCurrentClipboardOperation(generation)) {
          this.openPasteFallback();
        }
      }
    );
  }

  openPasteFallback(): void {
    if (!this.isEditingDraft) {
      return;
    }

    this.showPasteFallback = true;
    this.pasteFallbackText = '';
  }

  useFallbackPasteText(): void {
    if (!this.isEditingDraft) {
      return;
    }

    // Text typed into the box supersedes any clipboard read still in flight.
    this.startClipboardOperation();
    this.handlePastedText(this.pasteFallbackText);
  }

  /** Ticking the mismatch warning fills that one row's proposed values immediately. */
  acceptPasteRowNameMismatch(pasteRow: ParsedPasteRow): void {
    if (!this.isEditingDraft || pasteRow.kind !== 'ok' || !pasteRow.nameMismatch) {
      return;
    }

    this.rows = applyAiChatPasteRows(this.rows, [pasteRow]);
    this.pasteRows = this.pasteRows.filter((candidate) => candidate !== pasteRow);
  }

  dismissPasteReview(): void {
    this.pasteRows = [];
  }

  /** Only an open dialog on its edit step, not saving, may change the draft from the clipboard. */
  private get isEditingDraft(): boolean {
    return this.open && this.step === 'edit' && !this.saving;
  }

  private startClipboardOperation(): number {
    return ++this.clipboardGeneration;
  }

  private isCurrentClipboardOperation(generation: number): boolean {
    return generation === this.clipboardGeneration && this.isEditingDraft;
  }

  private handlePastedText(text: string): void {
    this.showPasteFallback = false;
    const parsed = parseAiChatPasteText(text, this.rows);

    const readyToApply = parsed.filter(
      (parsedRow): parsedRow is Extract<ParsedPasteRow, { kind: 'ok' }> => parsedRow.kind === 'ok' && !parsedRow.nameMismatch
    );
    if (readyToApply.length > 0) {
      this.rows = applyAiChatPasteRows(this.rows, readyToApply);
    }

    // Only the rows still needing attention - an error, or a name mismatch awaiting its tick - stay
    // in the review list; a row already filled in has nothing left for the operator to do here.
    this.pasteRows = parsed.filter((parsedRow) => parsedRow.kind === 'error' || parsedRow.nameMismatch);
  }

  get canReview(): boolean {
    return this.changingCount > 0 && !this.saving;
  }

  reviewChanges(): void {
    if (!this.canReview) {
      return;
    }

    this.error = '';
    this.step = 'confirm';
    // The rows confirmed are the rows reviewed: a clipboard answer arriving now must not change them.
    this.startClipboardOperation();
  }

  backToEdit(): void {
    if (this.saving) {
      return;
    }

    this.step = 'edit';
    this.startClipboardOperation();
  }

  cancel(): void {
    if (this.saving) {
      return;
    }

    this.closed.emit();
  }

  apply(): void {
    if (!this.canReview) {
      return;
    }

    const items = reorderSettingsBulkRequestItems(this.rows);
    if (items.length === 0) {
      return;
    }

    this.saving = true;
    this.error = '';
    this.productService.setBulkReorderSettings(items).subscribe({
      next: (result) => {
        this.saving = false;
        this.applied.emit(result.changedCount);
        this.closed.emit();
      },
      error: (failure: unknown) => {
        this.saving = false;
        // The draft is kept either way - nothing here resets a row's proposed value - so a refused
        // or conflicted attempt costs the operator no typed edit.
        this.step = 'edit';

        const conflicts = reorderSettingsBulkConflicts(failure);
        if (conflicts) {
          this.markConflicts(conflicts);
          this.error = reorderSettingsBulkErrorMessage(
            failure,
            'The reorder settings of some products changed since they were read. Review the marked rows and apply again.'
          );
          return;
        }

        const refusedItems = reorderSettingsBulkRefusedItems(failure);
        if (refusedItems) {
          this.markRefusals(refusedItems);
        }
        this.error = reorderSettingsBulkErrorMessage(
          failure,
          'Failed to change those reorder settings. Nothing was changed; try again.'
        );
      }
    });
  }

  /**
   * A `409`'s own answer for each conflicting row: its current values move to what the server just
   * reported - the fresh expected values the next Apply sends - and it is marked for re-review.
   */
  private markConflicts(conflicts: readonly { productId: number; lowStockThreshold: number; restockTo: number }[]): void {
    const byId = new Map(conflicts.map((conflict) => [conflict.productId, conflict]));
    this.rows = this.rows.map((row) => {
      const conflict = byId.get(row.productId);
      if (!conflict) {
        return row;
      }
      return {
        ...row,
        currentLowStockThreshold: conflict.lowStockThreshold,
        currentRestockTo: conflict.restockTo,
        serverMessage: "This product's reorder settings changed since they were read. Review before applying again."
      };
    });
  }

  private markRefusals(refusedItems: readonly { productId: number; message: string }[]): void {
    const byId = new Map(refusedItems.map((refusal) => [refusal.productId, refusal]));
    this.rows = this.rows.map((row) => {
      const refusal = byId.get(row.productId);
      return refusal ? { ...row, serverMessage: refusal.message } : row;
    });
  }

  private reset(): void {
    // Closing or reopening withdraws every clipboard operation the previous draft started.
    this.startClipboardOperation();
    this.step = 'edit';
    this.rows = [];
    this.commonLowStockThreshold = null;
    this.commonRestockTo = null;
    this.saving = false;
    this.error = '';
    this.showCopyFallback = false;
    this.copyFallbackText = '';
    this.showPasteFallback = false;
    this.pasteFallbackText = '';
    this.pasteRows = [];
  }

  /**
   * Hands the panel to the browser as a modal, the same way `ProductGstRuleBulkComponent` does: the
   * top layer, the inert page behind it and the `::backdrop` are the platform's, and the browser's
   * own close request is answered as Cancel.
   */
  private openAsModal(panel: HTMLDialogElement): void {
    // Angular hands this same element back whenever a view holding one of this component's view
    // queries is created or destroyed, and moving between the edit and the confirm step does exactly
    // that (`#firstField` lives inside the edit step). Without dropping the previous listeners first,
    // one Escape - or one backdrop click - would be answered as two Cancels, and `showModal()` would
    // be called again on a dialog the browser already has open.
    this.unlistenPanel();
    this.panel = panel;
    if (!panel.open && typeof panel.showModal === 'function') {
      panel.showModal();
    }

    this.firstField?.nativeElement.focus();

    this.panelListeners.push(
      this.renderer.listen(panel, 'cancel', (event: Event) => {
        event.preventDefault();
        this.cancel();
      }),
      this.renderer.listen(panel, 'click', (event: MouseEvent) => {
        if (event.target === panel) {
          this.cancel();
        }
      })
    );
  }

  private unlistenPanel(): void {
    for (const unlisten of this.panelListeners) {
      unlisten();
    }
    this.panelListeners.length = 0;
  }

  private closePanel(): void {
    this.unlistenPanel();

    const panel = this.panel;
    this.panel = undefined;
    panel?.close();
  }
}
