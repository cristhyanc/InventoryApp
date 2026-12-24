import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, TestRequest, provideHttpClientTesting } from '@angular/common/http/testing';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { ActivatedRoute, convertToParamMap, provideRouter } from '@angular/router';
import { BehaviorSubject } from 'rxjs';
import { ConfigService } from '../../services/config.service';
import { OFFLINE_BANNER_MESSAGE } from '../../pwa/offline-banner.component';
import { ConnectionStub, stubNavigatorOnLine } from '../../pwa/connection-status.spec-helpers';
import { FeedbackCategory, MAX_MESSAGE_LENGTH, PRODUCT_NAME_REQUIRED, MESSAGE_REQUIRED, CATEGORY_REQUIRED } from './feedback-draft';
import { FeedbackFormComponent } from './feedback-form.component';
import {
  FEEDBACK_CARD_WARNING,
  FEEDBACK_LOOKUP_ERROR_MESSAGE,
  FEEDBACK_LOOKUP_OFFLINE_MESSAGE,
  FEEDBACK_SUBMIT_ERROR_MESSAGE,
  FEEDBACK_RETRY_SAME_LABEL,
  FEEDBACK_SUBMIT_UNCERTAIN_MESSAGE,
  FEEDBACK_SUBMIT_UNCERTAIN_OFFLINE_MESSAGE,
  FEEDBACK_SUBMIT_OFFLINE_MESSAGE,
  FEEDBACK_SUCCESS_HEADING,
  FEEDBACK_UNAVAILABLE_MESSAGE,
  throttledAfterUncertainMessage,
  throttledMessage
} from './feedback-messages';
import { FeedbackPageComponent } from './feedback-page.component';

const API = '/api';
const LOOKUP = `${API}/public/feedback/lookup`;
const SUBMIT = `${API}/public/feedback/submissions`;
const TOKEN = 'synthetic-token-0123456789';
const LABEL = 'Level 3 snack machine';

interface Harness {
  fixture: ComponentFixture<FeedbackPageComponent>;
  httpMock: HttpTestingController;
  connection: ConnectionStub;
  params: BehaviorSubject<ReturnType<typeof convertToParamMap>>;
}

let current: Harness | null = null;

function render(token: string | null = TOKEN, online = true): Harness {
  const connection = stubNavigatorOnLine(online);
  const params = new BehaviorSubject(convertToParamMap(token === null ? {} : { token }));

  TestBed.configureTestingModule({
    imports: [FeedbackPageComponent],
    providers: [
      provideRouter([]),
      provideHttpClient(),
      provideHttpClientTesting(),
      { provide: ConfigService, useValue: { apiBaseUrl: API } },
      { provide: ActivatedRoute, useValue: { paramMap: params.asObservable() } }
    ]
  });

  const fixture = TestBed.createComponent(FeedbackPageComponent);
  document.body.appendChild(fixture.nativeElement);
  fixture.detectChanges();
  current = { fixture, httpMock: TestBed.inject(HttpTestingController), connection, params };
  return current;
}

function el<T extends HTMLElement = HTMLElement>(harness: Harness, testId: string): T | null {
  return harness.fixture.nativeElement.querySelector(`[data-testid="${testId}"]`) as T | null;
}

function text(harness: Harness, testId: string): string {
  return el(harness, testId)?.textContent?.trim() ?? '';
}

/** Answers the lookup with the label and renders the form. */
function loaded(harness: Harness = render()): Harness {
  const lookup = harness.httpMock.expectOne(LOOKUP);
  lookup.flush({ publicLabel: LABEL });
  harness.fixture.detectChanges();
  return harness;
}

function chooseCategory(harness: Harness, category: FeedbackCategory): void {
  const radio = harness.fixture.nativeElement.querySelector(`#feedback-category-${category}`) as HTMLInputElement;
  radio.click();
  harness.fixture.detectChanges();
}

function type(harness: Harness, testId: string, value: string): void {
  const input = el<HTMLInputElement | HTMLTextAreaElement>(harness, testId)!;
  input.value = value;
  input.dispatchEvent(new Event('input'));
  harness.fixture.detectChanges();
}

function pressSend(harness: Harness): void {
  el<HTMLButtonElement>(harness, 'feedback-submit')!.click();
  harness.fixture.detectChanges();
}

function fillValid(harness: Harness): void {
  chooseCategory(harness, 'MachineFault');
  type(harness, 'feedback-selection-code', 'A4');
  type(harness, 'feedback-message', 'It took my coins and did not vend.');
}

function form(harness: Harness): FeedbackFormComponent {
  const debug = harness.fixture.debugElement.query((node) => node.componentInstance instanceof FeedbackFormComponent);
  return debug.componentInstance as FeedbackFormComponent;
}

function sendOnce(harness: Harness): TestRequest {
  pressSend(harness);
  return harness.httpMock.expectOne(SUBMIT);
}

/**
 * The public customer feedback page (issue #1412), rendered for real over `HttpTestingController`:
 * the link lookup and its states, every category's fields, validation, each answer to a send, the
 * one-request-id-per-draft rule, and that nothing is stored anywhere.
 */
describe('FeedbackPageComponent (issue #1412)', () => {
  afterEach(() => {
    current?.httpMock.verify();
    current?.connection.restore();
    current?.fixture.destroy();
    current?.fixture.nativeElement.remove();
    current = null;
    TestBed.resetTestingModule();
  });

  describe('looking up the link', () => {
    it('shows a loading state, sends only the token in the body, then shows the public label alone', () => {
      const harness = render();
      expect(el(harness, 'feedback-loading')).not.toBeNull();

      const lookup = harness.httpMock.expectOne(LOOKUP);
      expect(lookup.request.method).toBe('POST');
      expect(lookup.request.body).toEqual({ token: TOKEN });
      expect(lookup.request.urlWithParams).toBe(LOOKUP);
      lookup.flush({ publicLabel: LABEL });
      harness.fixture.detectChanges();

      expect(el(harness, 'feedback-loading')).toBeNull();
      expect(text(harness, 'feedback-public-label')).toBe(`About: ${LABEL}`);
      expect(el(harness, 'feedback-form')).not.toBeNull();
    });

    it.each([
      [404, { message: FEEDBACK_UNAVAILABLE_MESSAGE }],
      [400, { title: 'One or more validation errors occurred.' }]
    ])('shows the one unavailable message for a %s', (status, body) => {
      const harness = render();
      harness.httpMock.expectOne(LOOKUP).flush(body, { status, statusText: 'Refused' });
      harness.fixture.detectChanges();

      expect(el(harness, 'feedback-unavailable')?.querySelector('h2')?.textContent?.trim()).toBe(FEEDBACK_UNAVAILABLE_MESSAGE);
      expect(el(harness, 'feedback-form')).toBeNull();
      expect(el(harness, 'feedback-public-label')).toBeNull();
    });

    it('shows the same unavailable message for a link with no token, without asking the API', () => {
      const harness = render('   ');

      harness.httpMock.expectNone(LOOKUP);
      expect(el(harness, 'feedback-unavailable')).not.toBeNull();
    });

    it('offers a retry after a server error, and the retry loads the form', () => {
      const harness = render();
      harness.httpMock.expectOne(LOOKUP).flush(null, { status: 503, statusText: 'Unavailable' });
      harness.fixture.detectChanges();
      expect(text(harness, 'feedback-lookup-error')).toContain(FEEDBACK_LOOKUP_ERROR_MESSAGE);

      el<HTMLButtonElement>(harness, 'feedback-lookup-retry')!.click();
      harness.fixture.detectChanges();
      loaded(harness);

      expect(el(harness, 'feedback-form')).not.toBeNull();
    });

    it('waits while offline, shows the offline indicator, and loads by itself once back online', () => {
      const harness = render(TOKEN, false);

      harness.httpMock.expectNone(LOOKUP);
      expect(text(harness, 'feedback-lookup-offline')).toBe(FEEDBACK_LOOKUP_OFFLINE_MESSAGE);
      expect(text(harness, 'offline-banner')).toBe(OFFLINE_BANNER_MESSAGE);

      harness.connection.goOnline();
      harness.fixture.detectChanges();
      loaded(harness);

      expect(el(harness, 'feedback-form')).not.toBeNull();
    });

    it('sets a no-referrer policy while shown and takes it away when left', () => {
      const harness = loaded();
      expect(document.head.querySelector('meta[name="referrer"]')?.getAttribute('content')).toBe('no-referrer');

      harness.fixture.destroy();

      expect(document.head.querySelector('meta[name="referrer"]')).toBeNull();
    });
  });

  describe('the form', () => {
    it('warns, visibly, never to enter card details, and links the Privacy Policy without a referrer', () => {
      const harness = loaded();

      expect(text(harness, 'feedback-card-warning')).toContain(FEEDBACK_CARD_WARNING);
      const link = el<HTMLAnchorElement>(harness, 'feedback-privacy-link')!;
      expect(link.getAttribute('href')).toBe('/privacy-policy');
      expect(link.getAttribute('rel')).toContain('noreferrer');
      expect(link.getAttribute('target')).toBe('_blank');
    });

    it.each([
      ['ProductSuggestion', true, false],
      ['Restock', false, true],
      ['MachineFault', false, true],
      ['PaymentIssue', false, true],
      ['General', false, false]
    ] as const)('for %s shows the product field: %s, the selection number field: %s', (category, product, selection) => {
      const harness = loaded();
      chooseCategory(harness, category);

      expect(el(harness, 'feedback-product-name') !== null).toBe(product);
      expect(el(harness, 'feedback-selection-code') !== null).toBe(selection);
      expect(el(harness, 'feedback-message')).not.toBeNull();
      expect(el(harness, 'feedback-reply-email')).not.toBeNull();
    });

    it('counts the characters left in the message', () => {
      const harness = loaded();
      expect(text(harness, 'feedback-message-count')).toBe(`${MAX_MESSAGE_LENGTH} characters left`);

      type(harness, 'feedback-message', 'Hello');

      expect(text(harness, 'feedback-message-count')).toBe(`${MAX_MESSAGE_LENGTH - 5} characters left`);
      expect(el(harness, 'feedback-message')!.getAttribute('maxlength')).toBe(String(MAX_MESSAGE_LENGTH));
    });

    it('offers the rating as five keyboard-operable radios in a labelled group, and lets it be cleared', () => {
      const harness = loaded();
      const radios = Array.from(harness.fixture.nativeElement.querySelectorAll('input[name="rating"]')) as HTMLInputElement[];

      expect(radios.map((radio) => radio.type)).toEqual(['radio', 'radio', 'radio', 'radio', 'radio']);
      expect(radios[0].closest('fieldset')?.querySelector('legend')?.textContent).toContain('How would you rate this machine?');
      expect(radios.map((radio) => radio.closest('label')?.textContent?.replace('★', '').trim())).toEqual([
        '1 star',
        '2 stars',
        '3 stars',
        '4 stars',
        '5 stars'
      ]);

      radios[3].click();
      harness.fixture.detectChanges();
      expect(text(harness, 'feedback-rating-value')).toBe('4 of 5');

      el<HTMLButtonElement>(harness, 'feedback-rating-clear')!.click();
      harness.fixture.detectChanges();
      expect(el(harness, 'feedback-rating-value')).toBeNull();
      expect(document.activeElement).toBe(radios[0]);
    });

    it('shows each problem beside its field, focuses the summary, and sends nothing', () => {
      const harness = loaded();

      pressSend(harness);

      harness.httpMock.expectNone(SUBMIT);
      expect(document.activeElement).toBe(el(harness, 'feedback-error-summary'));
      expect(text(harness, 'feedback-error-category')).toBe(CATEGORY_REQUIRED);
      expect(text(harness, 'feedback-error-message')).toBe(MESSAGE_REQUIRED);
      const message = el(harness, 'feedback-message')!;
      expect(message.getAttribute('aria-invalid')).toBe('true');
      expect(message.getAttribute('aria-describedby')).toContain('feedback-message-error');

      chooseCategory(harness, 'ProductSuggestion');
      expect(text(harness, 'feedback-error-productName')).toBe(PRODUCT_NAME_REQUIRED);

      // A summary entry moves focus to its field.
      el<HTMLButtonElement>(harness, 'feedback-error-summary-message')!.click();
      expect(document.activeElement).toBe(message);
    });

    it('sends the draft once, says it was sent, and focuses the confirmation', () => {
      const harness = loaded();
      fillValid(harness);
      type(harness, 'feedback-reply-email', 'sam@example.com');

      const request = sendOnce(harness);
      expect(request.request.method).toBe('POST');
      expect(request.request.body).toEqual({
        token: TOKEN,
        clientRequestId: form(harness).currentRequestId,
        category: 'MachineFault',
        message: 'It took my coins and did not vend.',
        rating: null,
        selectionCode: 'A4',
        replyEmail: 'sam@example.com',
        productName: null,
        website: null
      });
      harness.fixture.detectChanges();
      expect(el<HTMLButtonElement>(harness, 'feedback-submit')!.disabled).toBe(true);
      expect(text(harness, 'feedback-status')).toBe('Sending your feedback…');

      request.flush({ status: 'received' }, { status: 202, statusText: 'Accepted' });
      harness.fixture.detectChanges();

      expect(el(harness, 'feedback-form')).toBeNull();
      expect(text(harness, 'feedback-success-heading')).toBe(FEEDBACK_SUCCESS_HEADING);
      expect(document.activeElement).toBe(el(harness, 'feedback-success-heading'));
      expect(text(harness, 'feedback-status')).toContain(FEEDBACK_SUCCESS_HEADING);
    });

    it('sends a double tap only once', () => {
      const harness = loaded();
      fillValid(harness);

      const button = el<HTMLButtonElement>(harness, 'feedback-submit')!;
      button.click();
      button.click();
      form(harness).submit();
      harness.fixture.detectChanges();

      const requests = harness.httpMock.match(SUBMIT);
      expect(requests).toHaveLength(1);
      requests[0].flush({ status: 'received' }, { status: 202, statusText: 'Accepted' });
    });

    function fail(request: TestRequest, status: number): void {
      if (status === 0) {
        request.error(new ProgressEvent('error'), { status: 0, statusText: 'Unknown Error' });
      } else {
        request.flush(null, { status, statusText: 'Failed' });
      }
    }

    function fieldsLocked(harness: Harness): boolean {
      return el<HTMLFieldSetElement>(harness, 'feedback-fields')!.disabled;
    }

    const ORIGINAL = 'It took my coins and did not vend.';

    /**
     * The API answers a repeated request id with what it saved first, so after a send that may have
     * been saved the feedback must not change: the customer could otherwise edit it, retry, and be
     * told "sent" for words that were never stored.
     */
    it.each([
      ['a server error', 500],
      ['a lost response', 0]
    ])('locks the feedback after %s and only resends the identical body with the same id', (_name, status) => {
      const harness = loaded();
      fillValid(harness);
      type(harness, 'feedback-reply-email', 'sam@example.com');
      const requestId = form(harness).currentRequestId;

      const first = sendOnce(harness);
      const firstBody = JSON.parse(JSON.stringify(first.request.body));
      fail(first, status);
      harness.fixture.detectChanges();

      expect(text(harness, 'feedback-notice')).toBe(FEEDBACK_SUBMIT_UNCERTAIN_MESSAGE);
      expect(document.activeElement).toBe(el(harness, 'feedback-notice'));
      expect(fieldsLocked(harness)).toBe(true);
      const button = el<HTMLButtonElement>(harness, 'feedback-submit')!;
      expect(button.disabled).toBe(false);
      expect(button.textContent?.trim()).toBe(FEEDBACK_RETRY_SAME_LABEL);

      // An attempted edit changes nothing: not the control, not what is sent.
      type(harness, 'feedback-message', 'Something completely different');
      type(harness, 'feedback-reply-email', 'other@example.com');
      chooseCategory(harness, 'General');
      expect(el<HTMLTextAreaElement>(harness, 'feedback-message')!.value).toBe(ORIGINAL);
      expect(el<HTMLInputElement>(harness, 'feedback-reply-email')!.value).toBe('sam@example.com');

      const retry = sendOnce(harness);
      expect(retry.request.body).toEqual(firstBody);
      expect(retry.request.body.clientRequestId).toBe(requestId);
      retry.flush({ status: 'received' }, { status: 202, statusText: 'Accepted' });
      harness.fixture.detectChanges();
      expect(el(harness, 'feedback-success')).not.toBeNull();

      // After the success: a fresh, editable draft with a new id.
      el<HTMLButtonElement>(harness, 'feedback-send-another')!.click();
      harness.fixture.detectChanges();
      expect(fieldsLocked(harness)).toBe(false);
      expect(el<HTMLTextAreaElement>(harness, 'feedback-message')!.value).toBe('');
      expect(form(harness).currentRequestId).not.toBe(requestId);
      type(harness, 'feedback-message', 'New feedback');
      expect(el<HTMLTextAreaElement>(harness, 'feedback-message')!.value).toBe('New feedback');
    });

    it('ignores an edit made while the first send is in flight, and a retry sends what was sent', () => {
      const harness = loaded();
      fillValid(harness);

      const first = sendOnce(harness);
      const firstBody = JSON.parse(JSON.stringify(first.request.body));
      harness.fixture.detectChanges();
      expect(fieldsLocked(harness)).toBe(true);

      type(harness, 'feedback-message', 'Edited while sending');
      type(harness, 'feedback-selection-code', 'Z9');
      (harness.fixture.nativeElement.querySelector('#feedback-rating-5') as HTMLInputElement).click();
      harness.fixture.detectChanges();
      expect(el<HTMLTextAreaElement>(harness, 'feedback-message')!.value).toBe(ORIGINAL);
      expect(el(harness, 'feedback-rating-value')).toBeNull();

      fail(first, 503);
      harness.fixture.detectChanges();
      const retry = sendOnce(harness);
      expect(retry.request.body).toEqual(firstBody);
      retry.flush({ status: 'received' }, { status: 202, statusText: 'Accepted' });
    });

    it('waits for the connection to resend a body whose response was lost while offline', () => {
      const harness = loaded();
      fillValid(harness);

      const first = sendOnce(harness);
      const firstBody = JSON.parse(JSON.stringify(first.request.body));
      harness.connection.goOffline();
      fail(first, 0);
      harness.fixture.detectChanges();

      expect(text(harness, 'feedback-notice')).toBe(FEEDBACK_SUBMIT_UNCERTAIN_OFFLINE_MESSAGE);
      expect(fieldsLocked(harness)).toBe(true);
      pressSend(harness);
      harness.httpMock.expectNone(SUBMIT);
      expect(text(harness, 'feedback-notice')).toBe(FEEDBACK_SUBMIT_UNCERTAIN_OFFLINE_MESSAGE);

      harness.connection.goOnline();
      harness.fixture.detectChanges();
      const retry = sendOnce(harness);
      expect(retry.request.body).toEqual(firstBody);
      retry.flush({ status: 'received' }, { status: 202, statusText: 'Accepted' });
    });

    it('lets the customer edit again after a definite refusal, keeping the request id', () => {
      const harness = loaded();
      fillValid(harness);
      const requestId = form(harness).currentRequestId;

      sendOnce(harness).flush(
        { status: 400, title: 'The feedback could not be sent.', detail: 'The selection code must be 20 characters or fewer.' },
        { status: 400, statusText: 'Bad Request' }
      );
      harness.fixture.detectChanges();
      expect(fieldsLocked(harness)).toBe(false);
      expect(el<HTMLButtonElement>(harness, 'feedback-submit')!.textContent?.trim()).toBe('Send feedback');

      type(harness, 'feedback-message', 'Corrected message');
      const retry = sendOnce(harness);
      expect(retry.request.body.message).toBe('Corrected message');
      expect(retry.request.body.clientRequestId).toBe(requestId);
      retry.flush({ status: 'received' }, { status: 202, statusText: 'Accepted' });
    });

    it('falls back to a fixed sentence for a 400 that carries no detail, and stays editable', () => {
      const harness = loaded();
      fillValid(harness);

      sendOnce(harness).flush({ title: 'The feedback could not be sent.' }, { status: 400, statusText: 'Bad Request' });
      harness.fixture.detectChanges();

      expect(text(harness, 'feedback-notice')).toBe(FEEDBACK_SUBMIT_ERROR_MESSAGE);
      expect(fieldsLocked(harness)).toBe(false);
    });

    it('keeps the draft editable after a first send is throttled, and the retry reuses the id', () => {
      const harness = loaded();
      fillValid(harness);
      const requestId = form(harness).currentRequestId;

      sendOnce(harness).flush(null, { status: 429, statusText: 'Too Many Requests' });
      harness.fixture.detectChanges();
      expect(text(harness, 'feedback-notice')).toBe(throttledMessage(null));
      expect(fieldsLocked(harness)).toBe(false);

      const retry = sendOnce(harness);
      expect(retry.request.body.clientRequestId).toBe(requestId);
      retry.flush({ status: 'received' }, { status: 202, statusText: 'Accepted' });
    });

    it.each([
      { name: 'without a usable Retry-After', headers: {} as Record<string, string>, seconds: null, wait: 'an hour' },
      { name: 'with Retry-After 600', headers: { 'Retry-After': '600' }, seconds: 600, wait: '10 minutes' }
    ])('stays locked and says the first try may be saved when a retry after an uncertain outcome is throttled, $name', ({ headers, seconds, wait }) => {
      const harness = loaded();
      fillValid(harness);

      const first = sendOnce(harness);
      const firstBody = JSON.parse(JSON.stringify(first.request.body));
      fail(first, 0);
      harness.fixture.detectChanges();
      sendOnce(harness).flush(null, { status: 429, statusText: 'Too Many Requests', headers });
      harness.fixture.detectChanges();

      const notice = text(harness, 'feedback-notice');
      expect(notice).toBe(throttledAfterUncertainMessage(seconds));
      expect(notice).toContain('may already have been saved');
      expect(notice).toContain("it can't be edited now");
      expect(notice).toContain(`send the same feedback again in ${wait}`);
      expect(notice).not.toContain('not sent');
      expect(fieldsLocked(harness)).toBe(true);
      expect(el<HTMLButtonElement>(harness, 'feedback-submit')!.textContent!.trim()).toBe(FEEDBACK_RETRY_SAME_LABEL);

      type(harness, 'feedback-message', 'A changed message.');
      const retry = sendOnce(harness);
      expect(retry.request.body).toEqual(firstBody);
      expect(retry.request.body.clientRequestId).toBe(firstBody.clientRequestId);
      retry.flush({ status: 'received' }, { status: 202, statusText: 'Accepted' });
    });

    it('replaces the request id only after a success, when another draft is started', () => {
      const harness = loaded();
      fillValid(harness);
      const first = form(harness).currentRequestId;
      sendOnce(harness).flush({ status: 'received' }, { status: 202, statusText: 'Accepted' });
      harness.fixture.detectChanges();

      el<HTMLButtonElement>(harness, 'feedback-send-another')!.click();
      harness.fixture.detectChanges();

      expect(form(harness).currentRequestId).not.toBe(first);
      expect(el<HTMLTextAreaElement>(harness, 'feedback-message')!.value).toBe('');
      expect(document.activeElement).toBe(harness.fixture.nativeElement.querySelector('#feedback-category-ProductSuggestion'));
    });

    it('says when to try again after a 429 that carries a usable Retry-After', () => {
      const harness = loaded();
      fillValid(harness);

      sendOnce(harness).flush(null, { status: 429, statusText: 'Too Many Requests', headers: { 'Retry-After': '600' } });
      harness.fixture.detectChanges();

      expect(text(harness, 'feedback-notice')).toBe(throttledMessage(600));
      expect(text(harness, 'feedback-notice')).toContain('try again in 10 minutes');
    });

    it("shows the server's own refusal sentence for a 400", () => {
      const harness = loaded();
      fillValid(harness);

      sendOnce(harness).flush(
        { status: 400, title: 'The feedback could not be sent.', detail: 'Enter a valid email address of 254 characters or fewer, or leave it empty.' },
        { status: 400, statusText: 'Bad Request' }
      );
      harness.fixture.detectChanges();

      expect(text(harness, 'feedback-notice')).toBe('Enter a valid email address of 254 characters or fewer, or leave it empty.');
    });

    it('shows the unavailable state when the link stopped working before the send', () => {
      const harness = loaded();
      fillValid(harness);

      sendOnce(harness).flush({ message: FEEDBACK_UNAVAILABLE_MESSAGE }, { status: 404, statusText: 'Not Found' });
      harness.fixture.detectChanges();

      expect(el(harness, 'feedback-unavailable')).not.toBeNull();
      expect(el(harness, 'feedback-form')).toBeNull();
    });

    it('sends nothing while offline, keeps the draft, and sends it with the same id once back online', () => {
      const harness = loaded();
      fillValid(harness);
      const requestId = form(harness).currentRequestId;

      harness.connection.goOffline();
      harness.fixture.detectChanges();
      pressSend(harness);

      harness.httpMock.expectNone(SUBMIT);
      expect(text(harness, 'offline-banner')).toBe(OFFLINE_BANNER_MESSAGE);
      expect(text(harness, 'feedback-notice')).toBe(FEEDBACK_SUBMIT_OFFLINE_MESSAGE);
      expect(el<HTMLTextAreaElement>(harness, 'feedback-message')!.value).toBe('It took my coins and did not vend.');

      harness.connection.goOnline();
      harness.fixture.detectChanges();
      const request = sendOnce(harness);
      expect(request.request.body.clientRequestId).toBe(requestId);
      request.flush({ status: 'received' }, { status: 202, statusText: 'Accepted' });
    });

    it('sends what a script typed into the hidden honeypot, so the API can drop it', () => {
      const harness = loaded();
      fillValid(harness);
      type(harness, 'feedback-website', 'https://spam.example');

      const request = sendOnce(harness);
      expect(request.request.body.website).toBe('https://spam.example');
      request.flush({ status: 'received' }, { status: 202, statusText: 'Accepted' });

      const honeypot = el(harness, 'feedback-website');
      expect(honeypot).toBeNull(); // the success state replaced the form
    });

    it('hides the honeypot from people, assistive technology and the keyboard', () => {
      const harness = loaded();
      const honeypot = el<HTMLInputElement>(harness, 'feedback-website')!;

      expect(honeypot.tabIndex).toBe(-1);
      expect(honeypot.closest('[aria-hidden="true"]')).not.toBeNull();
    });
  });

  it('writes nothing about the draft to localStorage, sessionStorage, IndexedDB or a cookie', () => {
    const setItem = jest.spyOn(Storage.prototype, 'setItem');
    const cookie = jest.spyOn(document, 'cookie', 'set');
    const open = jest.fn();
    const previousIndexedDb = Object.getOwnPropertyDescriptor(window, 'indexedDB');
    Object.defineProperty(window, 'indexedDB', { configurable: true, value: { open } });

    try {
      const harness = loaded();
      chooseCategory(harness, 'ProductSuggestion');
      type(harness, 'feedback-product-name', 'Sparkling water');
      type(harness, 'feedback-message', 'Please add sparkling water');
      type(harness, 'feedback-reply-email', 'sam@example.com');
      (harness.fixture.nativeElement.querySelector('#feedback-rating-5') as HTMLInputElement).click();
      harness.fixture.detectChanges();

      const failed = sendOnce(harness);
      failed.flush(null, { status: 500, statusText: 'Error' });
      harness.fixture.detectChanges();
      sendOnce(harness).flush({ status: 'received' }, { status: 202, statusText: 'Accepted' });
      harness.fixture.detectChanges();

      expect(setItem).not.toHaveBeenCalled();
      expect(cookie).not.toHaveBeenCalled();
      expect(open).not.toHaveBeenCalled();
    } finally {
      setItem.mockRestore();
      cookie.mockRestore();
      if (previousIndexedDb) {
        Object.defineProperty(window, 'indexedDB', previousIndexedDb);
      } else {
        delete (window as { indexedDB?: unknown }).indexedDB;
      }
    }
  });
});
