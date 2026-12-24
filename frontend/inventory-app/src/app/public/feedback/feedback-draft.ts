/**
 * The customer's side of one feedback draft on the public machine page (issue #1412): what the
 * categories are, which fields each one asks for, how long each field may be, and what the request
 * body to `POST api/public/feedback/submissions` (issue #1425) is built from.
 *
 * The limits and the sentences mirror `Inventory.Domain.Feedback.CustomerFeedbackPolicy`, which is
 * the authority: the server validates every submission again and its refusal is shown when it
 * disagrees. Checking here first only saves a customer a round trip and puts each message beside
 * its own field. Nothing here touches storage, the network or the clock.
 */

/** The five categories, by the exact names the API accepts. */
export type FeedbackCategory = 'ProductSuggestion' | 'Restock' | 'MachineFault' | 'PaymentIssue' | 'General';

export interface FeedbackCategoryOption {
  value: FeedbackCategory;
  label: string;
  hint: string;
}

export const FEEDBACK_CATEGORIES: readonly FeedbackCategoryOption[] = [
  { value: 'ProductSuggestion', label: 'Suggest a product', hint: 'Something you would like this machine to sell.' },
  { value: 'Restock', label: 'Restock', hint: 'A product you wanted was sold out.' },
  { value: 'MachineFault', label: 'Machine fault', hint: 'The machine did not vend or is not working.' },
  { value: 'PaymentIssue', label: 'Payment issue', hint: 'You were charged but did not get your product.' },
  { value: 'General', label: 'General feedback', hint: 'Anything else about this machine.' }
];

export const MAX_MESSAGE_LENGTH = 1000;
export const MAX_SELECTION_CODE_LENGTH = 20;
export const MAX_REPLY_EMAIL_LENGTH = 254;
export const MAX_PRODUCT_NAME_LENGTH = 120;
export const RATINGS: readonly number[] = [1, 2, 3, 4, 5];

/** Whether the category asks for the product's name: only a suggestion does, and it is required there. */
export function asksForProductName(category: FeedbackCategory | null): boolean {
  return category === 'ProductSuggestion';
}

/** Whether the category asks for the machine's selection number (optional where it is asked). */
export function asksForSelectionCode(category: FeedbackCategory | null): boolean {
  return category === 'MachineFault' || category === 'PaymentIssue' || category === 'Restock';
}

/** What the customer has entered so far, exactly as typed. */
export interface FeedbackDraft {
  category: FeedbackCategory | null;
  message: string;
  rating: number | null;
  selectionCode: string;
  replyEmail: string;
  productName: string;
  /** The hidden honeypot field: a person never sees it, so anything in it was filled in by a script. */
  website: string;
}

export function emptyDraft(): FeedbackDraft {
  return { category: null, message: '', rating: null, selectionCode: '', replyEmail: '', productName: '', website: '' };
}

/** The fields an error can be shown beside, in the order they appear on the page. */
export type FeedbackField = 'category' | 'productName' | 'selectionCode' | 'message' | 'rating' | 'replyEmail';

export const FEEDBACK_FIELD_ORDER: readonly FeedbackField[] = [
  'category',
  'productName',
  'selectionCode',
  'message',
  'rating',
  'replyEmail'
];

export type FeedbackErrors = Partial<Record<FeedbackField, string>>;

export const CATEGORY_REQUIRED = 'Choose what your feedback is about.';
export const MESSAGE_REQUIRED = 'Enter your feedback.';
export const MESSAGE_TOO_LONG = `Feedback must be ${MAX_MESSAGE_LENGTH} characters or fewer.`;
export const PRODUCT_NAME_REQUIRED = 'Enter the product you would like to see.';
export const PRODUCT_NAME_TOO_LONG = `The product name must be ${MAX_PRODUCT_NAME_LENGTH} characters or fewer.`;
export const SELECTION_CODE_TOO_LONG = `The selection number must be ${MAX_SELECTION_CODE_LENGTH} characters or fewer.`;
export const REPLY_EMAIL_INVALID = 'Enter a valid email address, like name@example.com, or leave it empty.';
export const RATING_INVALID = 'Choose from 1 to 5 stars, or clear the rating.';

/**
 * A single plain address: one `@`, something before it, a host with a dot inside it after it, and no
 * whitespace. The server's own check (`MailAddress` plus "the host has a dot") is the authority; this
 * only catches the obvious typing mistakes before the round trip. Written without a regular
 * expression so its cost is linear in the length of what was typed.
 */
function looksLikeEmail(value: string): boolean {
  if (/\s/.test(value)) {
    return false;
  }
  const parts = value.split('@');
  if (parts.length !== 2 || parts[0].length === 0) {
    return false;
  }
  const host = parts[1];
  const dot = host.indexOf('.');
  return dot > 0 && dot < host.length - 1 && !host.endsWith('.');
}

/** Every problem with the draft, one sentence per field; an empty object means it can be sent. */
export function validateDraft(draft: FeedbackDraft): FeedbackErrors {
  const errors: FeedbackErrors = {};

  if (draft.category === null) {
    errors.category = CATEGORY_REQUIRED;
  }

  const message = draft.message.trim();
  if (message.length === 0) {
    errors.message = MESSAGE_REQUIRED;
  } else if (message.length > MAX_MESSAGE_LENGTH) {
    errors.message = MESSAGE_TOO_LONG;
  }

  if (asksForProductName(draft.category)) {
    const productName = draft.productName.trim();
    if (productName.length === 0) {
      errors.productName = PRODUCT_NAME_REQUIRED;
    } else if (productName.length > MAX_PRODUCT_NAME_LENGTH) {
      errors.productName = PRODUCT_NAME_TOO_LONG;
    }
  }

  if (asksForSelectionCode(draft.category) && draft.selectionCode.trim().length > MAX_SELECTION_CODE_LENGTH) {
    errors.selectionCode = SELECTION_CODE_TOO_LONG;
  }

  if (draft.rating !== null && !RATINGS.includes(draft.rating)) {
    errors.rating = RATING_INVALID;
  }

  const replyEmail = draft.replyEmail.trim();
  if (replyEmail.length > 0 && (replyEmail.length > MAX_REPLY_EMAIL_LENGTH || !looksLikeEmail(replyEmail))) {
    errors.replyEmail = REPLY_EMAIL_INVALID;
  }

  return errors;
}

/** The body of `POST api/public/feedback/submissions`, field for field as the API declares it. */
export interface FeedbackSubmissionBody {
  token: string;
  clientRequestId: string;
  category: FeedbackCategory;
  message: string;
  rating: number | null;
  selectionCode: string | null;
  replyEmail: string | null;
  productName: string | null;
  website: string | null;
}

/**
 * The request body for a draft `validateDraft` accepted. A field the chosen category does not ask
 * for is sent as `null` even if the customer typed into it under another category first, because
 * the server refuses a product name on anything but a suggestion and the customer can no longer see
 * what they typed there. Blank optional fields are `null`, as the server treats them.
 */
export function toSubmissionBody(draft: FeedbackDraft, token: string, clientRequestId: string): FeedbackSubmissionBody {
  if (draft.category === null) {
    throw new Error('A draft without a category cannot be sent.');
  }

  return {
    token,
    clientRequestId,
    category: draft.category,
    message: draft.message.trim(),
    rating: draft.rating,
    selectionCode: asksForSelectionCode(draft.category) ? optional(draft.selectionCode) : null,
    replyEmail: optional(draft.replyEmail),
    productName: asksForProductName(draft.category) ? optional(draft.productName) : null,
    website: optional(draft.website)
  };
}

function optional(value: string): string | null {
  const trimmed = value.trim();
  return trimmed.length === 0 ? null : trimmed;
}
