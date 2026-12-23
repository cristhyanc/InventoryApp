import { Component, OnDestroy } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { Subscription } from 'rxjs';
import { ReportingService, SiteCommissionAgreement } from '../../../services/reporting.service';
import { ToastService } from '../../../services/toast.service';
import { SiteListItem } from '../../../models/models';
import { SiteService } from '../../../services/site.service';
import { SupportSessionService } from '../../../support-session/support-session.service';
import { BusinessTimeZoneService } from '../../../formatting/business-time-zone.service';
import { toDateValue, todaysBusinessDate } from '../../../formatting/business-time-zone';
import { EndCommissionAgreementComponent } from './end-commission-agreement.component';
import {
  COMMISSION_TYPE_PERCENTAGE, COMMISSION_TYPE_PER_TRANSACTION, PAID_TO_MAX_LENGTH,
  amountPerTransactionRefusal, basisLabel, commissionTermsLabel, commissionTypeLabel,
  isPerTransaction, isSameParty, paidToLabel, paidToRefusal
} from '../../../features/reports/shared/commission-terms';

/** The calendar date of an API date or date-time, e.g. `2026-01-01T00:00:00` -> `2026-01-01`. */
function dateOnly(value: string): string {
  return value.slice(0, 10);
}

/**
 * Dedicated page for the site commission agreement workflow, split out of `AdminComponent`
 * (issue #388, Admin split 1/3). Owns the agreement form and the current-agreements table;
 * `ReportingService` remains the sole authority for persisting and loading agreements, so no
 * commission formula or rate conversion is reimplemented here.
 *
 * Since issue #1254 each row of that table also offers **End agreement**, which is how a site's
 * rate changes: the add refuses any overlap, so an open-ended agreement blocked every later one for
 * ever. The action itself - its date picker, its past-date warning and its confirmation - is
 * `EndCommissionAgreementComponent`, composed in here; this page keeps the API call, the toast and
 * the reload.
 */
@Component({
  selector: 'app-site-commission-agreements',
  standalone: true,
  imports: [CommonModule, FormsModule, RouterLink, EndCommissionAgreementComponent],
  template: `
    <div class="page">
      <header class="page-header">
        <div>
          <a routerLink="/admin" class="btn-link text-sm">&larr; Back to Admin</a>
          <h1 class="page-title mt-2">Site Commission Agreements</h1>
          <p class="page-subtitle">Rates are effective-dated and apply to sales from the selected date onward.</p>
        </div>
      </header>

      <section class="card" aria-labelledby="commission-help-title" data-testid="commission-help">
        <div class="card-body text-sm">
          <h2 id="commission-help-title" class="card-title">How site commission works</h2>
          <p class="mt-2"><strong>Percentage of sales</strong> pays a rate of the site's gross sales, card sales or sales ex GST.</p>
          <p class="mt-2"><strong>Fixed amount per transaction</strong> pays the same amount once for each completed card or cash sale worth more than $0.00. Sales of $0.00 or less, refunds and cancelled sales do not count, and no GST is added to the amount.</p>
          <p class="mt-2">Several parties can be paid at one site: add one agreement for each and name who it is paid to in <strong>Paid to</strong>. Leave Paid to blank for the site itself. The site's commission is the sum of every party's, and one party can have only one agreement covering a date.</p>
        </div>
      </section>

      <section class="card">
        <div class="card-header">
          <h2 class="card-title">Site Commission Agreement</h2>
        </div>
        <div class="card-body">
          <div class="grid gap-4 sm:grid-cols-2">
            <div class="field">
              <label class="field-label" for="commission-site">Site</label>
              <select id="commission-site" [(ngModel)]="commissionSiteId"><option [ngValue]="null">Select a site</option>@for (site of sites; track site.siteId) { <option [ngValue]="site.siteId">{{ site.name }}</option> }</select>
            </div>
            <div class="field">
              <label class="field-label" for="commission-paid-to">Paid to (optional)</label>
              <input id="commission-paid-to" type="text" placeholder="Site" [maxlength]="paidToMaxLength" aria-describedby="commission-paid-to-hint" [(ngModel)]="commissionPaidTo" />
              <p id="commission-paid-to-hint" class="field-hint">Leave blank when the commission is paid to the site itself.</p>
            </div>
            <div class="field">
              <label class="field-label" for="commission-type">Commission type</label>
              <select id="commission-type" [(ngModel)]="commissionType"><option [ngValue]="percentageType">Percentage of sales</option><option [ngValue]="perTransactionType">Fixed amount per transaction</option></select>
            </div>
            @if (isPerTransactionForm) {
              <div class="field">
                <label class="field-label" for="commission-amount">Amount per transaction ($)</label>
                <input id="commission-amount" type="number" min="0.01" max="10" step="0.01" [(ngModel)]="commissionAmountPerTransaction" />
              </div>
            } @else {
              <div class="field">
                <label class="field-label" for="commission-rate">Rate (%)</label>
                <input id="commission-rate" type="number" min="0" max="100" step="0.01" [(ngModel)]="commissionRate" />
              </div>
              <div class="field">
                <label class="field-label" for="commission-basis">Basis</label>
                <select id="commission-basis" [(ngModel)]="commissionBasis"><option [ngValue]="0">Gross Sales</option><option [ngValue]="1">Card Sales</option><option [ngValue]="2">Sales ex GST</option></select>
              </div>
            }
            <div class="field">
              <label class="field-label" for="commission-effective-from">Effective from</label>
              <input id="commission-effective-from" type="date" [(ngModel)]="commissionEffectiveFrom" />
            </div>
            <div class="field">
              <label class="field-label" for="commission-frequency">Frequency</label>
              <select id="commission-frequency" [(ngModel)]="commissionFrequency"><option [ngValue]="0">None</option><option [ngValue]="1">Monthly</option><option [ngValue]="2">Quarterly</option></select>
            </div>
            <div class="field">
              <label class="field-label" for="commission-due-days">Due days after period end (optional)</label>
              <input id="commission-due-days" type="number" min="0" [(ngModel)]="commissionDueDays" />
            </div>
          </div>
          <div aria-live="polite">
            @if (runningTogether.length) {
              <div class="alert alert-info mt-4" data-testid="commission-run-together">
                <p>From {{ commissionEffectiveFrom | date:'dd/MM/yyyy' }} this site already has these agreements. They will run together with this one, and the site's commission is the sum of all of them:</p>
                <ul class="mt-2 list-disc pl-5">
                  @for (existing of runningTogether; track existing.id) {
                    <li>{{ paidTo(existing) }}: {{ termsLabel(existing) }}@if (isSamePartyAsForm(existing)) { <strong> (same party as this agreement, so the save will be refused until that agreement is ended)</strong>}</li>
                  }
                  <li>{{ formPaidTo }}: {{ formTermsLabel }} (this agreement)</li>
                </ul>
              </div>
            }
          </div>
          <button type="button" class="btn btn-primary mt-3" [disabled]="loading || sessionActive" (click)="saveCommissionAgreement()">Save agreement</button>
          @if (commissionAgreements.length) {
            <div class="mt-5 overflow-x-auto border-t border-md-gray-200 pt-4">
              <h3 class="mb-2 text-sm font-semibold text-md-gray-800">Current agreements</h3>
              <table class="table">
                <thead class="table-head"><tr><th scope="col" class="table-cell">Site</th><th scope="col" class="table-cell">Paid to</th><th scope="col" class="table-cell">Type</th><th scope="col" class="table-cell">Effective</th><th scope="col" class="table-cell table-num">Rate or amount</th><th scope="col" class="table-cell">Frequency</th><th scope="col" class="table-cell">Basis</th><th scope="col" class="table-cell table-num">Due days</th>@if (!sessionActive) { <th scope="col" class="table-cell">Actions</th> }</tr></thead>
                <tbody>@for (agreement of commissionAgreements; track agreement.id) { <tr class="table-row"><td class="table-cell">{{ siteName(agreement.siteId) }}</td><td class="table-cell">{{ paidTo(agreement) }}</td><td class="table-cell">{{ typeLabel(agreement) }}</td><td class="table-cell">{{ agreement.effectiveFrom | date:'dd/MM/yyyy' }}@if (agreement.effectiveTo) { - {{ agreement.effectiveTo | date:'dd/MM/yyyy' }}}</td><td class="table-cell table-num">{{ termsLabel(agreement) }}</td><td class="table-cell">{{ frequencyLabel(agreement.frequency) }}</td><td class="table-cell">{{ agreementBasisLabel(agreement) }}</td><td class="table-cell table-num">{{ agreement.paymentDueDaysAfterPeriodEnd ?? '—' }}</td>@if (!sessionActive) { <td class="table-cell"><app-end-commission-agreement [agreement]="agreement" [timeZoneId]="timeZoneId" [saving]="loading" (agreementEnded)="endAgreement(agreement, $event)" /></td> }</tr> }</tbody>
              </table>
            </div>
          } @else { <p class="mt-4 text-sm value-muted">No site commission agreements have been configured.</p> }
        </div>
      </section>
    </div>
  `
})
export class SiteCommissionAgreementsComponent implements OnDestroy {
  loading = false;

  /**
   * The site picker's options and the name each stored agreement is labelled with, from the light
   * site list (issue #841): this page needs a site id and a site name, so it reads the endpoint
   * that returns exactly those rather than the site summaries, whose stock and revenue figures cost
   * one Nayax read per machine in the fleet.
   */
  sites: SiteListItem[] = [];
  commissionSiteId: number | null = null;
  commissionRate = 0;

  /**
   * The agreement's type (issue #1422): percentage of sales, the default and the only kind before
   * issue #1420, or a fixed amount per transaction, which hides the rate and basis.
   */
  commissionType = COMMISSION_TYPE_PERCENTAGE;
  commissionAmountPerTransaction: number | null = null;

  /** Who the agreement is paid to (issue #1421); blank is the site itself. */
  commissionPaidTo = '';

  readonly percentageType = COMMISSION_TYPE_PERCENTAGE;
  readonly perTransactionType = COMMISSION_TYPE_PER_TRANSACTION;
  readonly paidToMaxLength = PAID_TO_MAX_LENGTH;

  /**
   * Today's date in the business's own time zone (issue #1273), never the UTC date - which, from
   * midnight until the business's own UTC offset has elapsed, is still yesterday in a zone ahead of
   * UTC (e.g. Sydney). Set in the constructor rather than here: it needs `businessTimeZone`, which a
   * field initializer runs before the constructor body assigns.
   */
  commissionEffectiveFrom: string;
  commissionFrequency = 0;
  commissionBasis = 0;
  commissionDueDays: number | null = null;
  commissionAgreements: SiteCommissionAgreement[] = [];

  /**
   * Whether a support session is active (issue #659, extending #554): Save agreement disables
   * itself while it is, because a session grants `SiteCommissionsManage` - the capability this
   * page would otherwise gate the write on - and the backend refuses the write itself only by
   * its read-only method rule, never by withholding the capability. See
   * `SupportSessionService.active$`.
   */
  sessionActive = false;

  /**
   * The business's own IANA time zone, handed to the End agreement action so "has this date already
   * passed?" is asked in the business's calendar rather than the browser's or UTC's (issue #499).
   * `null` while it is still unknown, which that action falls back on the browser's local date for.
   */
  timeZoneId: string | null = null;

  private readonly sessionActiveSubscription: Subscription;
  private readonly timeZoneSubscription: Subscription;

  constructor(
    private readonly reportingService: ReportingService,
    private readonly toast: ToastService,
    private readonly siteService: SiteService,
    supportSession: SupportSessionService,
    businessTimeZone: BusinessTimeZoneService
  ) {
    this.commissionEffectiveFrom = toDateValue(todaysBusinessDate(businessTimeZone.timeZoneId));
    this.sessionActiveSubscription = supportSession.active$.subscribe((active) => (this.sessionActive = active));
    this.timeZoneSubscription = businessTimeZone.timeZoneId$.subscribe((zone) => (this.timeZoneId = zone));
    this.loadCommissionAgreements();
    this.siteService.getList().subscribe({ next: sites => this.sites = sites, error: () => this.sites = [] });
  }

  ngOnDestroy(): void {
    this.sessionActiveSubscription.unsubscribe();
    this.timeZoneSubscription.unsubscribe();
  }

  saveCommissionAgreement(): void {
    // Checked here as well as disabled in the template, so the write is actually unavailable
    // rather than merely inert - the endpoint refuses it either way.
    if (this.sessionActive) {
      return;
    }
    const refusal = this.formRefusal();
    if (refusal) {
      this.toast.error(refusal);
      return;
    }
    this.loading = true;
    this.reportingService.saveSiteCommissionAgreement(this.formPayload()).subscribe({
      next: () => { this.loading = false; this.toast.success('Site commission agreement saved.'); this.loadCommissionAgreements(); },
      error: err => { this.loading = false; this.toast.error(this.extractErrorMessage(err, 'Unable to save the commission agreement.')); }
    });
  }

  get isPerTransactionForm(): boolean {
    return this.commissionType === COMMISSION_TYPE_PER_TRANSACTION;
  }

  /**
   * The site's stored agreements that already cover the form's start date (issue #1422), so the
   * combined commission is clear before the new agreement is saved. Dates are compared as the
   * calendar dates the API stores them on; whether the new one is accepted stays the server's call.
   */
  get runningTogether(): SiteCommissionAgreement[] {
    const start = this.commissionEffectiveFrom;
    if (this.commissionSiteId == null || !start) {
      return [];
    }
    return this.commissionAgreements.filter(agreement =>
      agreement.siteId === this.commissionSiteId
      && dateOnly(agreement.effectiveFrom) <= start
      && (!agreement.effectiveTo || dateOnly(agreement.effectiveTo) >= start));
  }

  get formPaidTo(): string { return paidToLabel(this.commissionPaidTo); }

  get formTermsLabel(): string {
    const label = this.isPerTransactionForm
      ? commissionTermsLabel({ commissionType: COMMISSION_TYPE_PER_TRANSACTION, amountPerTransaction: this.commissionAmountPerTransaction })
      : commissionTermsLabel({ commissionType: COMMISSION_TYPE_PERCENTAGE, commissionRate: (this.commissionRate ?? 0) / 100 });
    return label ?? 'amount not entered yet';
  }

  isSamePartyAsForm(agreement: SiteCommissionAgreement): boolean {
    return isSameParty(agreement.paidTo, this.commissionPaidTo);
  }

  /**
   * Ends one agreement on the confirmed date (issue #1254). The guard matches `saveCommissionAgreement`'s
   * and the rest of this build's: the control is hidden during a support session, and the handler
   * refuses as well, so the write is unavailable rather than merely invisible - the endpoint refuses
   * it either way, by the central read-only method rule.
   */
  endAgreement(agreement: SiteCommissionAgreement, endDate: string): void {
    if (this.sessionActive || agreement.id == null || !endDate) {
      return;
    }
    this.loading = true;
    this.reportingService.endSiteCommissionAgreement(agreement.id, endDate).subscribe({
      next: () => { this.loading = false; this.toast.success('Site commission agreement ended.'); this.loadCommissionAgreements(); },
      error: err => { this.loading = false; this.toast.error(this.extractErrorMessage(err, 'Unable to end the commission agreement.')); }
    });
  }

  loadCommissionAgreements(): void {
    this.reportingService.siteCommissionAgreements().subscribe({
      next: agreements => this.commissionAgreements = agreements,
      error: () => this.toast.error('Unable to load site commission agreements.')
    });
  }

  siteName(siteId: number): string { return this.sites.find(site => site.siteId === siteId)?.name ?? `Site ${siteId}`; }
  frequencyLabel(frequency: number): string { return ['None', 'Monthly', 'Quarterly'][frequency] ?? 'Unknown'; }
  paidTo(agreement: SiteCommissionAgreement): string { return paidToLabel(agreement.paidTo); }
  typeLabel(agreement: SiteCommissionAgreement): string { return commissionTypeLabel(agreement); }
  termsLabel(agreement: SiteCommissionAgreement): string { return commissionTermsLabel(agreement) ?? '—'; }

  /** A per-transaction agreement has no basis (issue #1420). */
  agreementBasisLabel(agreement: SiteCommissionAgreement): string {
    return isPerTransaction(agreement) ? '—' : basisLabel(agreement.basis);
  }

  /**
   * The first rule the form breaks, checked before submitting with the same rules the API applies
   * (issue #1422); the server stays the authority and its own refusal is still shown on a 400/409.
   */
  private formRefusal(): string | null {
    const paidToProblem = paidToRefusal(this.commissionPaidTo);
    if (paidToProblem) return paidToProblem;
    const dueDaysInvalid = this.commissionDueDays != null && this.commissionDueDays < 0;
    if (this.isPerTransactionForm) {
      if (this.commissionSiteId == null || !this.commissionEffectiveFrom || dueDaysInvalid) {
        return 'Enter a site, a valid amount per transaction, and effective date.';
      }
      return amountPerTransactionRefusal(this.commissionAmountPerTransaction);
    }
    if (this.commissionSiteId == null || this.commissionRate < 0 || this.commissionRate > 100 || !this.commissionEffectiveFrom || dueDaysInvalid) {
      return 'Enter a site, valid commission rate, and effective date.';
    }
    return null;
  }

  /**
   * The body to post. A percentage agreement is posted exactly as before issue #1420 - no type,
   * which the API reads as percentage - and a per-transaction one carries its type and amount and
   * neither a rate nor a basis. Paid to is sent trimmed, and only when it names someone.
   */
  private formPayload(): SiteCommissionAgreement {
    const base = {
      siteId: this.commissionSiteId!,
      effectiveFrom: this.commissionEffectiveFrom,
      frequency: this.commissionFrequency,
      paymentDueDaysAfterPeriodEnd: this.commissionDueDays
    };
    const terms: Partial<SiteCommissionAgreement> = this.isPerTransactionForm
      ? { commissionType: COMMISSION_TYPE_PER_TRANSACTION, amountPerTransaction: this.commissionAmountPerTransaction }
      : { commissionRate: this.commissionRate / 100, basis: this.commissionBasis };
    const paidTo = this.commissionPaidTo.trim();
    return { ...base, ...terms, ...(paidTo ? { paidTo } : {}) };
  }

  private extractErrorMessage(err: unknown, fallback: string): string {
    const body = (err as { error?: unknown } | undefined)?.error;
    if (typeof body === 'string') return body;
    const problem = body as { message?: string; detail?: string; title?: string } | undefined;
    return problem?.message ?? problem?.detail ?? problem?.title ?? fallback;
  }
}
