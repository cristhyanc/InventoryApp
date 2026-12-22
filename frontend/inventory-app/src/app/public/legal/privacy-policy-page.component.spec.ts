import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { LEGAL_EFFECTIVE_DATE } from './legal-effective-date';
import { PrivacyPolicyPageComponent } from './privacy-policy-page.component';

function text(element: Element | null | undefined): string {
  return (element?.textContent ?? '').replace(/\s+/g, ' ').trim();
}

function render(): HTMLElement {
  TestBed.configureTestingModule({ imports: [PrivacyPolicyPageComponent], providers: [provideRouter([])] });
  const fixture = TestBed.createComponent(PrivacyPolicyPageComponent);
  fixture.detectChanges();
  return fixture.nativeElement as HTMLElement;
}

/**
 * The published Privacy Policy (issue #1214): the owner-approved copy, with no placeholder left. The
 * layout itself - the table of contents, the numbered sections, the business details and the
 * keyboard behaviour - is `LegalPageComponent`'s own spec.
 */
describe('PrivacyPolicyPageComponent (issue #1214)', () => {
  afterEach(() => {
    TestBed.resetTestingModule();
  });

  it('renders the Privacy Policy heading and the shared effective date, with no introduction', () => {
    const host = render();

    expect(text(host.querySelector('h1'))).toBe('Restockroo Privacy Policy');
    expect(text(host.querySelector('[data-testid="legal-effective-date"]'))).toBe(`Effective date: ${LEGAL_EFFECTIVE_DATE}`);
    expect(host.querySelector('[data-testid="legal-introduction"]')).toBeNull();
  });

  it('renders the approved eleven section headings in order', () => {
    const host = render();

    const headings = Array.from(host.querySelectorAll('section h2')).map((heading) => text(heading));
    expect(headings).toEqual([
      '1. Who we are',
      '2. Information we collect',
      '3. How we use information',
      '4. Who receives information',
      '5. AI and supplier-price collection',
      '6. Hosting and overseas processing',
      '7. Browser storage',
      '8. Security and retention',
      '9. Access, correction and deletion',
      '10. Questions and complaints',
      '11. Changes'
    ]);
  });

  it('carries no placeholder, draft review note or bracketed instruction', () => {
    const pageText = text(render());

    expect(pageText).not.toContain('[');
    expect(pageText).not.toMatch(/insert|placeholder|review notes|before publication|Approved content/i);
  });

  it('includes the receipt-scanning disclosure (issue #1202) in the AI section', () => {
    const section = render().querySelector('#ai-and-supplier-price-collection')!;

    expect(text(section)).toContain(
      'When you scan a receipt, Restockroo sends the receipt image or PDF, along with the names and IDs of your active products and suppliers, to Anthropic so that it can read the receipt and suggest matches.'
    );
    expect(text(section)).toContain('it is stored with the purchase when you save it unless you remove it first.');
  });

  it('lists what is collected as bullets, and links the contact email and the OAIC', () => {
    const host = render();

    expect(host.querySelectorAll('#information-we-collect li')).toHaveLength(7);
    expect(host.querySelector('#who-we-are a[href="mailto:admin@restockroo.com.au"]')).not.toBeNull();
    expect(host.querySelector('#questions-and-complaints a[href="https://www.oaic.gov.au"]')).not.toBeNull();
  });

  it('discloses the machine customer feedback a member of the public can submit (issue #1429)', () => {
    const host = render();

    expect(text(host.querySelector('#information-we-collect'))).toContain(
      'Feedback about a machine, sent by a member of the public through the link printed on that machine: the kind of feedback it is, their message and, where they give them, a star rating, the machine selection code the feedback is about and a reply email address. A suggestion also includes the name of the product being suggested. No account is needed to send feedback.'
    );
    expect(text(host.querySelector('#who-receives-information'))).toContain(
      'Restockroo hosts that feedback and shows it to the business operating that machine.'
    );
    expect(text(host.querySelector('#security-and-retention'))).toContain(
      'A reply email address given with machine feedback is erased automatically 90 days after the business marks that feedback Resolved.'
    );
    expect(host.querySelector('#security-and-retention a[href="mailto:admin@restockroo.com.au"]')).not.toBeNull();
  });

  it('says the business sees feedback by signing in and that Restockroo sends no feedback email (issue #1433)', () => {
    const section = text(render().querySelector('#who-receives-information'));

    expect(section).toContain(
      'The business sees new feedback when it signs in to Restockroo. Restockroo does not send any email about feedback, to the business or to the sender.'
    );
    expect(section).toContain(
      'Where the sender gives a reply email address, it is shown to that business so it can reply directly from its own email if it chooses; Restockroo does not use that address to send anything.'
    );
    expect(section).not.toContain('notify that business’s own users by email');
    expect(section).not.toContain('on the sender’s behalf');
  });

  it('no longer mentions Azure Communication Services anywhere in the policy (issue #1433)', () => {
    const page = text(render());

    expect(page).not.toContain('Azure Communication Services');
    expect(page).not.toContain('Communication Services');
  });

  it('keeps the 90-day reply email erase and the deletion request sentence unchanged (issue #1433)', () => {
    const section = text(render().querySelector('#security-and-retention'));

    expect(section).toContain(
      'A reply email address given with machine feedback is erased automatically 90 days after the business marks that feedback Resolved.'
    );
    expect(section).toContain(
      'A feedback sender does not need an account to ask us to delete their feedback or reply email sooner: email admin@restockroo.com.au.'
    );
  });

  it('links onward to the Terms of Use page', () => {
    const crossLink = render().querySelector('[data-testid="legal-cross-link"]')!;

    expect(text(crossLink)).toBe('View Terms of Use');
    expect(crossLink.getAttribute('href')).toBe('/terms-of-use');
  });

  it('leaves out the export’s invented labels and actions', () => {
    const pageText = text(render());

    expect(pageText).not.toContain('Legal & Regulatory');
    expect(pageText).not.toContain('Restockroo Compliance Administration');
    expect(pageText).not.toContain('Contents Ledger');
    expect(pageText).not.toContain('Contact Privacy Desk');
    expect(pageText).not.toContain('Start free');
  });
});
