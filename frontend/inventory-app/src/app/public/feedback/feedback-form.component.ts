import { ChangeDetectorRef, Component, ElementRef, EventEmitter, Input, OnDestroy, Output, inject } from '@angular/core';
import { Subscription } from 'rxjs';
import { generateIdempotencyKey } from '../../components/pick-list/idempotency-key';
import { ConnectionStatusService } from '../../pwa/connection-status.service';
import { PRIVACY_POLICY_ROUTE } from '../legal/legal-routes';
import {
  FEEDBACK_CATEGORIES,
  FEEDBACK_FIELD_ORDER,
  FeedbackCategory,
  FeedbackDraft,
  FeedbackErrors,
  FeedbackField,
  MAX_MESSAGE_LENGTH,
  MAX_PRODUCT_NAME_LENGTH,
  MAX_REPLY_EMAIL_LENGTH,
  MAX_SELECTION_CODE_LENGTH,
  RATINGS,
  asksForProductName,
  asksForSelectionCode,
  emptyDraft,
  toSubmissionBody,
  validateDraft
} from './feedback-draft';
import {
  FEEDBACK_CARD_WARNING,
  FEEDBACK_EMAIL_PRIVACY_NOTE,
  FEEDBACK_ERROR_SUMMARY_HEADING,
  FEEDBACK_SENDING_MESSAGE,
  FEEDBACK_SUBMIT_ERROR_MESSAGE,
  FEEDBACK_SUBMIT_NETWORK_MESSAGE,
  FEEDBACK_SUBMIT_OFFLINE_MESSAGE,
  FEEDBACK_SUCCESS_HEADING,
  FEEDBACK_SUCCESS_MESSAGE,
  throttledMessage
} from './feedback-messages';
import { FeedbackSubmitOutcome, PublicFeedbackService } from './public-feedback.service';

/** The element id of each field an error can point at. */
export const FEEDBACK_FIELD_IDS: Record<FeedbackField, string> = {
  category: 'feedback-category-ProductSuggestion',
  productName: 'feedback-product-name',
  selectionCode: 'feedback-selection-code',
  message: 'feedback-message',
  rating: 'feedback-rating-1',
  replyEmail: 'feedback-reply-email'
};

const FIELD_LABELS: Record<FeedbackField, string> = {
  category: 'What is it about',
  productName: 'Product',
  selectionCode: 'Selection number',
  message: 'Your feedback',
  rating: 'Rating',
  replyEmail: 'Email'
};

/**
 * The customer's feedback form on the public machine page (issue #1412): one draft, sent once.
 *
 * **One request id per draft.** `requestId` is made when the draft starts and is sent with every
 * attempt to send it - a retry after a network error, a `5xx`, a `429` or going offline, and a second
 * tap that somehow got past the disabled button - so the API's idempotency (issue #1425) stores it at
 * most once. It is replaced only after the API accepted the draft and the customer starts another.
 *
 * **Nothing is kept anywhere but this component.** The draft is an ordinary field: no
 * `localStorage`, `sessionStorage`, IndexedDB or cookie, and the service worker caches no API
 * response (`ngsw-config.json` has no `dataGroups`). Losing the connection keeps the draft simply
 * because nothing clears it; closing the page loses it, by design.
 */
@Component({
  selector: 'app-feedback-form',
  standalone: true,
  templateUrl: './feedback-form.component.html'
})
export class FeedbackFormComponent implements OnDestroy {
  /** The link's token, sent only in the two API calls' bodies. */
  @Input({ required: true }) token!: string;

  /** The link has stopped working since the page loaded it; the page shows the unavailable state. */
  @Output() readonly unavailable = new EventEmitter<void>();

  readonly categories = FEEDBACK_CATEGORIES;
  readonly ratings = RATINGS;
  readonly fieldIds = FEEDBACK_FIELD_IDS;
  readonly maxMessageLength = MAX_MESSAGE_LENGTH;
  readonly maxProductNameLength = MAX_PRODUCT_NAME_LENGTH;
  readonly maxSelectionCodeLength = MAX_SELECTION_CODE_LENGTH;
  readonly maxReplyEmailLength = MAX_REPLY_EMAIL_LENGTH;
  readonly cardWarning = FEEDBACK_CARD_WARNING;
  readonly emailPrivacyNote = FEEDBACK_EMAIL_PRIVACY_NOTE;
  readonly errorSummaryHeading = FEEDBACK_ERROR_SUMMARY_HEADING;
  readonly successHeading = FEEDBACK_SUCCESS_HEADING;
  readonly successMessage = FEEDBACK_SUCCESS_MESSAGE;
  readonly privacyPolicyLink = `/${PRIVACY_POLICY_ROUTE}`;

  draft: FeedbackDraft = emptyDraft();
  errors: FeedbackErrors = {};
  /** Errors are shown once the customer has tried to send, and then kept current as they type. */
  showErrors = false;
  sending = false;
  sent = false;
  /** The latest send's problem, shown above the button; `null` when there is none. */
  notice: string | null = null;
  /** The polite live region's sentence: sending, sent, or nothing. */
  status = '';

  private requestId = generateIdempotencyKey();
  private inFlight: Subscription | null = null;

  private readonly feedback = inject(PublicFeedbackService);
  private readonly connection = inject(ConnectionStatusService);
  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);
  private readonly changes = inject(ChangeDetectorRef);

  /** The request id the next send will carry; exposed for tests and nothing else. */
  get currentRequestId(): string {
    return this.requestId;
  }

  get asksForProductName(): boolean {
    return asksForProductName(this.draft.category);
  }

  get asksForSelectionCode(): boolean {
    return asksForSelectionCode(this.draft.category);
  }

  get remainingMessageCharacters(): number {
    return Math.max(0, MAX_MESSAGE_LENGTH - this.draft.message.length);
  }

  /** The errors to list in the summary, in page order. */
  get summaryErrors(): { field: FeedbackField; label: string; message: string }[] {
    if (!this.showErrors) {
      return [];
    }
    return FEEDBACK_FIELD_ORDER.filter((field) => this.errors[field] !== undefined).map((field) => ({
      field,
      label: FIELD_LABELS[field],
      message: this.errors[field]!
    }));
  }

  errorFor(field: FeedbackField): string | null {
    return this.showErrors ? (this.errors[field] ?? null) : null;
  }

  describedBy(field: FeedbackField, ...others: string[]): string | null {
    const ids = [...others];
    if (this.errorFor(field) !== null) {
      ids.push(`${FEEDBACK_FIELD_IDS[field]}-error`);
    }
    return ids.length > 0 ? ids.join(' ') : null;
  }

  /** One text field's new value, as the customer typed it. */
  setText(field: 'message' | 'selectionCode' | 'replyEmail' | 'productName' | 'website', event: Event): void {
    this.draft[field] = (event.target as HTMLInputElement | HTMLTextAreaElement).value;
    this.onDraftChanged();
  }

  selectCategory(category: FeedbackCategory): void {
    this.draft.category = category;
    this.onDraftChanged();
  }

  setRating(rating: number | null): void {
    this.draft.rating = rating;
    this.onDraftChanged();
  }

  clearRating(): void {
    this.setRating(null);
    this.focusById(FEEDBACK_FIELD_IDS.rating);
  }

  onDraftChanged(): void {
    if (this.showErrors) {
      this.errors = validateDraft(this.draft);
    }
  }

  focusField(field: FeedbackField): void {
    const id = field === 'category' && this.draft.category !== null ? `feedback-category-${this.draft.category}` : FEEDBACK_FIELD_IDS[field];
    this.focusById(id);
  }

  submit(): void {
    // The button is disabled while sending; this guard is what makes a second tap that still
    // reaches the handler (a double submit from the keyboard, say) send nothing.
    if (this.sending || this.sent) {
      return;
    }

    this.errors = validateDraft(this.draft);
    this.showErrors = true;
    this.notice = null;

    if (Object.keys(this.errors).length > 0) {
      this.status = '';
      this.focusAfterRender('[data-testid="feedback-error-summary"]');
      return;
    }

    if (!this.connection.isOnline) {
      this.showNotice(FEEDBACK_SUBMIT_OFFLINE_MESSAGE);
      return;
    }

    this.sending = true;
    this.status = FEEDBACK_SENDING_MESSAGE;
    this.inFlight = this.feedback
      .submit(toSubmissionBody(this.draft, this.token, this.requestId))
      .subscribe((outcome) => this.onOutcome(outcome));
  }

  /** Starts a new, empty draft with a new request id; offered only after a draft was accepted. */
  startAnother(): void {
    this.draft = emptyDraft();
    this.errors = {};
    this.showErrors = false;
    this.notice = null;
    this.sent = false;
    this.status = '';
    this.requestId = generateIdempotencyKey();
    this.focusAfterRender(`#${FEEDBACK_FIELD_IDS.category}`);
  }

  ngOnDestroy(): void {
    this.inFlight?.unsubscribe();
  }

  private onOutcome(outcome: FeedbackSubmitOutcome): void {
    this.sending = false;
    this.inFlight = null;
    this.status = '';

    switch (outcome.kind) {
      case 'accepted':
        this.sent = true;
        this.status = `${FEEDBACK_SUCCESS_HEADING}. ${FEEDBACK_SUCCESS_MESSAGE}`;
        this.focusAfterRender('[data-testid="feedback-success-heading"]');
        return;
      case 'unavailable':
        this.unavailable.emit();
        return;
      case 'invalid':
        this.showNotice(outcome.detail ?? FEEDBACK_SUBMIT_ERROR_MESSAGE);
        return;
      case 'throttled':
        this.showNotice(throttledMessage(outcome.retryAfterSeconds));
        return;
      case 'network':
        this.showNotice(this.connection.isOnline ? FEEDBACK_SUBMIT_NETWORK_MESSAGE : FEEDBACK_SUBMIT_OFFLINE_MESSAGE);
        return;
      default:
        this.showNotice(FEEDBACK_SUBMIT_ERROR_MESSAGE);
    }
  }

  private showNotice(message: string): void {
    this.notice = message;
    this.focusAfterRender('[data-testid="feedback-notice"]');
  }

  private focusById(id: string): void {
    this.focusAfterRender(`#${id}`);
  }

  private focusAfterRender(selector: string): void {
    this.changes.detectChanges();
    this.host.nativeElement.querySelector<HTMLElement>(selector)?.focus();
  }
}
