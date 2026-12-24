import {
  CATEGORY_REQUIRED,
  FEEDBACK_CATEGORIES,
  FeedbackCategory,
  MAX_MESSAGE_LENGTH,
  MAX_PRODUCT_NAME_LENGTH,
  MAX_SELECTION_CODE_LENGTH,
  MESSAGE_REQUIRED,
  MESSAGE_TOO_LONG,
  PRODUCT_NAME_REQUIRED,
  PRODUCT_NAME_TOO_LONG,
  RATING_INVALID,
  REPLY_EMAIL_INVALID,
  SELECTION_CODE_TOO_LONG,
  asksForProductName,
  asksForSelectionCode,
  emptyDraft,
  toSubmissionBody,
  validateDraft
} from './feedback-draft';

function draftFor(category: FeedbackCategory, overrides: Partial<ReturnType<typeof emptyDraft>> = {}) {
  return { ...emptyDraft(), category, message: 'The machine is great', ...overrides };
}

/** Issue #1412: which fields each category asks for, and the client-side checks mirroring the API's. */
describe('feedback draft (issue #1412)', () => {
  it('offers exactly the five categories the API accepts, by their exact names', () => {
    expect(FEEDBACK_CATEGORIES.map((option) => option.value)).toEqual([
      'ProductSuggestion',
      'Restock',
      'MachineFault',
      'PaymentIssue',
      'General'
    ]);
  });

  it.each([
    ['ProductSuggestion', true, false],
    ['Restock', false, true],
    ['MachineFault', false, true],
    ['PaymentIssue', false, true],
    ['General', false, false]
  ] as const)('%s asks for a product name: %s, a selection number: %s', (category, product, selection) => {
    expect(asksForProductName(category)).toBe(product);
    expect(asksForSelectionCode(category)).toBe(selection);
  });

  it('asks for a category and a message before anything can be sent', () => {
    expect(validateDraft(emptyDraft())).toEqual({ category: CATEGORY_REQUIRED, message: MESSAGE_REQUIRED });
    expect(validateDraft(draftFor('General', { message: '   ' }))).toEqual({ message: MESSAGE_REQUIRED });
  });

  it('accepts a message of exactly the limit once trimmed, and refuses one over it', () => {
    expect(validateDraft(draftFor('General', { message: ` ${'a'.repeat(MAX_MESSAGE_LENGTH)} ` }))).toEqual({});
    expect(validateDraft(draftFor('General', { message: 'a'.repeat(MAX_MESSAGE_LENGTH + 1) }))).toEqual({
      message: MESSAGE_TOO_LONG
    });
  });

  it('requires the product name for a suggestion only, within its limit', () => {
    expect(validateDraft(draftFor('ProductSuggestion'))).toEqual({ productName: PRODUCT_NAME_REQUIRED });
    expect(validateDraft(draftFor('ProductSuggestion', { productName: 'a'.repeat(MAX_PRODUCT_NAME_LENGTH + 1) }))).toEqual({
      productName: PRODUCT_NAME_TOO_LONG
    });
    expect(validateDraft(draftFor('ProductSuggestion', { productName: 'Sparkling water' }))).toEqual({});
    // A category that does not ask for it ignores whatever is left in it.
    expect(validateDraft(draftFor('General', { productName: 'a'.repeat(500) }))).toEqual({});
  });

  it('keeps the selection number optional and within its limit where it is asked for', () => {
    expect(validateDraft(draftFor('MachineFault'))).toEqual({});
    expect(validateDraft(draftFor('PaymentIssue', { selectionCode: 'a'.repeat(MAX_SELECTION_CODE_LENGTH + 1) }))).toEqual({
      selectionCode: SELECTION_CODE_TOO_LONG
    });
    expect(validateDraft(draftFor('General', { selectionCode: 'a'.repeat(50) }))).toEqual({});
  });

  it('keeps the rating optional and whole stars from 1 to 5', () => {
    expect(validateDraft(draftFor('General', { rating: 5 }))).toEqual({});
    expect(validateDraft(draftFor('General', { rating: 0 }))).toEqual({ rating: RATING_INVALID });
    expect(validateDraft(draftFor('General', { rating: 6 }))).toEqual({ rating: RATING_INVALID });
  });

  it.each(['name', 'name@', 'name@example', 'two words@example.com', 'a@b@example.com'])(
    'refuses the reply email %s',
    (replyEmail) => {
      expect(validateDraft(draftFor('General', { replyEmail }))).toEqual({ replyEmail: REPLY_EMAIL_INVALID });
    }
  );

  it('accepts an empty or a plain reply email', () => {
    expect(validateDraft(draftFor('General', { replyEmail: '  ' }))).toEqual({});
    expect(validateDraft(draftFor('General', { replyEmail: ' sam@example.com ' }))).toEqual({});
  });

  describe('the request body', () => {
    it('trims every field, sends blank optional ones as null, and carries the token and request id', () => {
      expect(
        toSubmissionBody(draftFor('MachineFault', { message: '  Did not vend  ', selectionCode: ' 12 ', replyEmail: ' ' }), 'tok', 'req-1')
      ).toEqual({
        token: 'tok',
        clientRequestId: 'req-1',
        category: 'MachineFault',
        message: 'Did not vend',
        rating: null,
        selectionCode: '12',
        replyEmail: null,
        productName: null,
        website: null
      });
    });

    it('drops a field the chosen category does not ask for, even if it was typed under another one', () => {
      const body = toSubmissionBody(draftFor('General', { productName: 'Chips', selectionCode: 'A4' }), 'tok', 'req-1');

      expect(body.productName).toBeNull();
      expect(body.selectionCode).toBeNull();
      expect(toSubmissionBody(draftFor('ProductSuggestion', { productName: ' Chips ', selectionCode: 'A4' }), 'tok', 'r')).toEqual(
        expect.objectContaining({ productName: 'Chips', selectionCode: null })
      );
    });

    it('sends no payment field at all', () => {
      const body = toSubmissionBody(draftFor('PaymentIssue'), 'tok', 'req-1');

      expect(Object.keys(body).sort()).toEqual(
        ['category', 'clientRequestId', 'message', 'productName', 'rating', 'replyEmail', 'selectionCode', 'token', 'website'].sort()
      );
    });
  });
});
