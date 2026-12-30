import { CommonModule } from '@angular/common';
import { Component, OnInit } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { SiteListItem } from '../../models/models';
import {
  ReportingService, SiteCommissionParty, SiteCommissionReport, SiteCommissionRow, SiteCommissionTermSegment
} from '../../services/reporting.service';
import {
  SITE_PARTY_NAME, basisLabel, commissionTermsLabel, isPerTransaction
} from '../../features/reports/shared/commission-terms';

/** `2026-12-01T00:00:00` -> `01/12/2026`, read off the calendar date the API stores. */
function displayDate(value: string): string {
  const [year, month, day] = value.slice(0, 10).split('-');
  return `${day}/${month}/${year}`;
}
import { SiteService } from '../../services/site.service';
import { ProviderAvailabilityService } from '../../provider/provider-availability.service';
import { loadProviderList } from '../../provider/provider-list-load';
import { BusinessTimeZoneService } from '../../formatting/business-time-zone.service';
import { todaysBusinessDate } from '../../formatting/business-time-zone';

@Component({
  selector: 'app-site-commissions-report',
  standalone: true,
  imports: [CommonModule, FormsModule],
  template: `
<div class="page">
  <header class="page-header"><h1 class="page-title">Site Commissions</h1></header>
  <div class="card">
    <div class="card-body flex flex-wrap items-center gap-2">
      @for (option of periods; track option[0]) { <button type="button" class="btn btn-sm" [class.btn-primary]="period === option[0]" [class.btn-secondary]="period !== option[0]" (click)="selectPeriod(option[0])">{{ option[1] }}</button> }
      @if (sitesError) {
        <p data-testid="site-filter-error" class="ml-auto mr-2 text-md-body text-md-danger-text">{{ sitesError }}</p>
      } @else if (sites.length > 0) {
        <label class="ml-auto mr-2 text-md-body text-md-gray-600">Site <select class="ml-2 inline-block w-auto" [(ngModel)]="siteId"><option [ngValue]="null">All Sites</option>@for (site of sites; track site.siteId) { <option [ngValue]="site.siteId">{{ site.name }}</option> }</select></label>
      }
      <button type="button" class="btn btn-primary ml-auto" (click)="load()">Apply</button>
    </div>
    @if (period === 'custom') { <div class="card-footer flex flex-wrap items-center gap-3"><label class="text-md-body text-md-gray-600">From <input class="ml-1 inline-block w-auto" type="date" [(ngModel)]="from" /></label><label class="text-md-body text-md-gray-600">To <input class="ml-1 inline-block w-auto" type="date" [(ngModel)]="to" /></label></div> }
  </div>
  @if (loading) { <div class="card"><div class="card-body text-center"><span class="value-muted">Loading report...</span></div></div> }
  @else if (error) { <div class="alert alert-danger">{{ error }}</div> }
  @else if (report && unavailable) {
    <div class="alert alert-warning" role="status" data-testid="commission-unavailable">
      <p class="alert-title">Site commission is unavailable for this business right now.</p>
      <p>{{ unavailableDetail }}</p>
      <p>Nothing has changed about the commission agreements; they are read back as soon as the provider is usable again.</p>
    </div>
  }
  @else if (report) {
    <div class="card relative overflow-x-auto"><table class="table"><thead class="table-head"><tr><th scope="col" class="table-cell">Site</th><th scope="col" class="table-cell">Paid to</th><th scope="col" class="table-cell">Frequency</th><th scope="col" class="table-cell">Basis</th><th scope="col" class="table-cell">Eligible Sales</th><th scope="col" class="table-cell">Rate</th><th scope="col" class="table-cell">Due</th><th scope="col" class="table-cell">Details</th></tr></thead><tbody>@for (row of report.rows; track row.siteId) {
      @if (hasSeveralParties(row)) {
        <tr class="table-row" data-testid="commission-site-total"><td class="table-cell">{{ row.siteName }}</td><td class="table-cell">{{ partiesOf(row).length }} parties</td><td class="table-cell">{{ row.frequency }}</td><td class="table-cell">—</td><td class="table-cell">—</td><td class="table-cell">Several agreements</td><td class="table-cell"><strong>{{ money(row.commissionDue) }}</strong><span class="sr-only"> site total</span></td><td class="table-cell"><button type="button" class="btn btn-link" (click)="selected = row">Details</button></td></tr>
        @for (party of partiesOf(row); track party.paidTo) {
          <tr class="table-row" data-testid="commission-party-row"><td class="table-cell"><span class="sr-only">{{ row.siteName }}, </span></td><td class="table-cell pl-6">{{ party.paidTo }}</td><td class="table-cell"></td><td class="table-cell">{{ partyBasis(party) }}</td><td class="table-cell">{{ partyMeasure(party) }}</td><td class="table-cell">{{ partyTerms(party) }}@for (line of termSegmentLines(party); track $index) {<div class="value-muted">{{ line }}</div>}</td><td class="table-cell">{{ money(party.commissionDue) }}</td><td class="table-cell"></td></tr>
        }
      } @else {
        <tr class="table-row"><td class="table-cell">{{ row.siteName }}</td><td class="table-cell">{{ singlePaidTo(row) }}</td><td class="table-cell">{{ row.frequency }}</td><td class="table-cell">{{ singleBasis(row) }}</td><td class="table-cell">{{ singleMeasure(row) }}</td><td class="table-cell">{{ singleTerms(row) }}@for (line of singleTermSegmentLines(row); track $index) {<div class="value-muted">{{ line }}</div>}</td><td class="table-cell">{{ money(row.commissionDue) }}</td><td class="table-cell"><button type="button" class="btn btn-link" (click)="selected = row">Details</button></td></tr>
      }
    }</tbody></table></div>
    @if (selected) {
      <section class="card">
        <div class="card-header">
          <div><h2 class="card-title">{{ selected.siteName }}</h2><p class="page-subtitle">{{ selected.periodStart | date:'dd/MM/yyyy' }} - {{ selected.periodEnd | date:'dd/MM/yyyy' }}</p></div>
          <button type="button" class="btn btn-sm btn-secondary" (click)="selected = null">Close</button>
        </div>
        <div class="card-body">
          <div class="grid gap-2 sm:grid-cols-2"><div>Gross Sales <strong class="float-right">{{ money(selected.grossSales) }}</strong></div><div>Card Sales <strong class="float-right">{{ money(selected.cardSales) }}</strong></div><div>Cash Sales <strong class="float-right">{{ money(selected.cashSales) }}</strong></div><div>Commissionable Sales <strong class="float-right">{{ money(selected.eligibleSales) }}</strong></div><div>Commission Due <strong class="float-right">{{ money(selected.commissionDue) }}</strong></div></div>
          @if (partiesOf(selected).length) {
            <h3 class="card-title mt-5">Commission by party</h3>
            <div class="overflow-x-auto"><table class="table mt-2" data-testid="commission-party-breakdown"><thead class="table-head"><tr><th scope="col" class="table-cell">Paid to</th><th scope="col" class="table-cell">Rate or amount</th><th scope="col" class="table-cell table-num hidden sm:table-cell">Transactions or eligible sales</th><th scope="col" class="table-cell table-num">Commission Due</th></tr></thead><tbody>
              @for (party of partiesOf(selected); track party.paidTo) {
                <tr class="table-row"><td class="table-cell">{{ party.paidTo }}</td><td class="table-cell">{{ partyTerms(party) }}@for (line of termSegmentLines(party); track $index) {<div class="value-muted">{{ line }}</div>}<div class="value-muted sm:hidden">{{ partyMeasure(party) }}</div></td><td class="table-cell table-num hidden sm:table-cell">{{ partyMeasure(party) }}</td><td class="table-cell table-num">{{ money(party.commissionDue) }}@if (party.dataQuality) {<div class="text-md-warning-text">{{ party.dataQuality }}</div>}</td></tr>
              }
              <tr class="table-row font-semibold"><td class="table-cell">Site total</td><td class="table-cell"></td><td class="table-cell hidden sm:table-cell"></td><td class="table-cell table-num">{{ money(selected.commissionDue) }}</td></tr>
            </tbody></table></div>
          }
          <h3 class="card-title mt-5">Machine breakdown</h3>
          <div class="overflow-x-auto"><table class="table mt-2"><thead class="table-head"><tr><th scope="col" class="table-cell">Machine</th><th scope="col" class="table-cell table-num">Transactions</th><th scope="col" class="table-cell table-num">Sales</th><th scope="col" class="table-cell table-num">Commission Due</th></tr></thead><tbody>@for (machine of selected.machines; track machine.machineId) { <tr class="table-row"><td class="table-cell">{{ machine.machineName }}</td><td class="table-cell table-num">{{ machine.transactionCount }}</td><td class="table-cell table-num">{{ money(machine.grossSales) }}</td><td class="table-cell table-num">{{ money(machine.commissionDue) }}</td></tr> }</tbody></table></div>
          @if (selected.dataQuality) { <p class="mt-4 text-md-warning-text">{{ selected.dataQuality }}</p> }
        </div>
      </section>
    }
  }
  @if (selected && !unavailable) {
    <div><button type="button" class="btn btn-sm btn-secondary" (click)="printDetails()">Print details</button></div>
    <details class="card card-body">
      <summary class="card-title cursor-pointer">Products sold</summary>
      <table class="table mt-4">
        <thead class="table-head"><tr><th scope="col" class="table-cell">Product</th><th scope="col" class="table-cell table-num">Total Vends</th></tr></thead>
        <tbody>@for (product of selected.products; track product.productName) { <tr class="table-row"><td class="table-cell">{{ product.productName }}</td><td class="table-cell table-num">{{ product.totalVends }}</td></tr> }</tbody>
      </table>
    </details>
  }
</div>
` })
export class SiteCommissionsReportComponent implements OnInit {
  /**
   * The site filter's options, from the light site list (issue #841): the filter submits a site id
   * and shows a site name, so it reads the endpoint that returns exactly those instead of the site
   * summaries, whose stock and revenue figures cost one Nayax read per machine in the fleet.
   */
  sites: SiteListItem[] = []; report: SiteCommissionReport | null = null; selected: SiteCommissionRow | null = null;
  /**
   * Set when the site list could not be read for a reason that is not an availability answer
   * (issue #728). Sites come from the live Nayax fleet, so a business with no provider has no site
   * filter at all - which is not the same thing as a site read that failed, and must not look like
   * "All Sites" either way.
   */
  sitesError = '';
  siteId: number | null = null; loading = false; error = ''; period = 'thisMonth';

  /**
   * This month's start and today, both in the business's own time zone (issue #1273) - set in the
   * constructor rather than here, since that needs `businessTimeZone`, which a field initializer
   * runs before the constructor body assigns. See {@link selectPeriod}.
   */
  from: string; to: string;
  periods = [['thisMonth', 'This Month'], ['lastMonth', 'Last Month'], ['thisQuarter', 'This Quarter'], ['lastQuarter', 'Last Quarter'], ['currentFy', 'Current FY'], ['previousFy', 'Previous FY'], ['custom', 'Custom']];

  /**
   * Whether the API answered that commission could not be calculated at all (issue #731). A site is
   * known only from the live Nayax machine fleet, so when the provider is not usable the response
   * carries no rows - and an empty table here would read as "no site is owed anything", which is
   * the opposite of what happened. The page shows the reason instead of a table.
   *
   * <para>Only an explicit `false` withholds the table: a response that carries no flag at all is
   * an older API, which only ever returned an available report.</para>
   */
  get unavailable(): boolean {
    return this.report?.isAvailable === false;
  }

  /** The sentence the API gave for an unavailable report, with a safe fallback. */
  get unavailableDetail(): string {
    return this.report?.unavailableDetail
      ?? 'Nayax is not usable for this business right now, so no machine can be matched to a site. The amounts are '
      + 'not a measured zero.';
  }

  /**
   * This page carries no write control at all (issue #1251): every call it makes is a `GET`, so
   * unlike `SiteCommissionAgreementsComponent` it has no support-session rule to apply. The Record
   * Payment control issue #659 hid during a session is gone with payment recording itself.
   */
  constructor(
    private readonly reports: ReportingService,
    private readonly siteService: SiteService,
    private readonly provider: ProviderAvailabilityService,
    private readonly businessTimeZone: BusinessTimeZoneService
  ) {
    const today = this.businessToday();
    this.from = this.date(new Date(today.getFullYear(), today.getMonth(), 1));
    this.to = this.date(today);
  }
  ngOnInit(): void {
    loadProviderList(this.provider, 'machineFleet', () => this.siteService.getList()).subscribe(outcome => {
      this.sites = outcome.kind === 'listed' ? outcome.items : [];
      this.sitesError = outcome.kind === 'failed'
        ? 'The site list could not be loaded, so this report cannot be narrowed to one site.'
        : '';
    });
    this.load();
  }
  load(): void { this.loading = true; this.error = ''; this.selected = null; this.reports.siteCommissions({ from: this.from, to: this.to }, this.siteId).subscribe({ next: report => { this.report = report; this.loading = false; }, error: () => { this.error = 'Unable to load site commissions.'; this.loading = false; } }); }
  selectPeriod(period: string): void { this.period = period; const now = this.businessToday(); const month = now.getMonth(); const year = now.getFullYear(); if (period === 'thisMonth') { this.from = this.date(new Date(year, month, 1)); this.to = this.date(now); } else if (period === 'lastMonth') { this.from = this.date(new Date(year, month - 1, 1)); this.to = this.date(new Date(year, month, 0)); } else if (period.includes('Quarter')) { const quarter = Math.floor(month / 3) + (period === 'lastQuarter' ? -1 : 0); this.from = this.date(new Date(year, quarter * 3, 1)); this.to = this.date(period === 'thisQuarter' ? now : new Date(year, quarter * 3 + 3, 0)); } else if (period === 'currentFy' || period === 'previousFy') { const startYear = year - (month < 6 ? 1 : 0) - (period === 'previousFy' ? 1 : 0); this.from = this.date(new Date(startYear, 6, 1)); this.to = this.date(period === 'currentFy' ? now : new Date(startYear + 1, 5, 30)); } }
  printDetails(): void {
    if (!this.selected) return;
    const row = this.selected;
    const escape = (value: string) => value.replace(/[&<>"']/g, character => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[character]!));
    const money = (value: number) => this.money(value);
    const machines = row.machines.map(machine => `<tr><td>${escape(machine.machineName)}</td><td>${machine.transactionCount}</td><td>${money(machine.grossSales)}</td><td>${money(machine.commissionDue)}</td></tr>`).join('');
    const parties = this.partiesOf(row).map(party => `<tr><td>${escape(party.paidTo)}</td><td>${escape([this.partyTerms(party), ...this.termSegmentLines(party)].join('; '))}</td><td>${escape(this.partyMeasure(party))}</td><td>${money(party.commissionDue)}</td></tr>`).join('');
    const partySection = parties
      ? `<h2>Commission by party</h2><table><thead><tr><th>Paid to</th><th>Rate or amount</th><th>Transactions or eligible sales</th><th>Commission Due</th></tr></thead><tbody>${parties}<tr><td><strong>Site total</strong></td><td></td><td></td><td><strong>${money(row.commissionDue)}</strong></td></tr></tbody></table>`
      : '';
    const products = row.products.map(product => `<tr><td>${escape(product.productName)}</td><td>${product.totalVends}</td><td>${money(product.totalSales)}</td></tr>`).join('');
    const popup = window.open('', '_blank', 'width=900,height=700');
    if (!popup) return;
    popup.document.write(`<html><head><title>${escape(row.siteName)} commission details</title><style>body{font-family:Arial,sans-serif;margin:32px;color:#1e293b}table{width:100%;border-collapse:collapse;margin:16px 0}th,td{padding:8px;border-bottom:1px solid #cbd5e1;text-align:left}th{text-align:left;background:#f8fafc}td:not(:first-child),th:not(:first-child){text-align:right}.summary{display:grid;grid-template-columns:repeat(2,1fr);gap:8px}</style></head><body><h1>${escape(row.siteName)} - Site Commission Details</h1><p>${escape(row.periodStart.slice(0, 10))} to ${escape(row.periodEnd.slice(0, 10))}</p><div class="summary"><div>Gross Sales: <strong>${money(row.grossSales)}</strong></div><div>Card Sales: <strong>${money(row.cardSales)}</strong></div><div>Cash Sales: <strong>${money(row.cashSales)}</strong></div><div>Eligible Sales: <strong>${money(row.eligibleSales)}</strong></div><div>Commission Due: <strong>${money(row.commissionDue)}</strong></div></div>${partySection}<h2>Machine breakdown</h2><table><thead><tr><th>Machine</th><th>Transactions</th><th>Sales</th><th>Commission Due</th></tr></thead><tbody>${machines}</tbody></table><h2>Products sold</h2><table><thead><tr><th>Product</th><th>Total Vends</th><th>Total Sales</th></tr></thead><tbody>${products}</tbody></table></body></html>`);
    popup.document.close();
    popup.focus();
    popup.print();
  }

  /** Every party the API broke the site's commission down to (issue #1421); empty on an older API. */
  partiesOf(row: SiteCommissionRow): SiteCommissionParty[] { return row.parties ?? []; }
  hasSeveralParties(row: SiteCommissionRow): boolean { return this.partiesOf(row).length > 1; }

  /** "10.00%" or "$0.20 per transaction"; a party whose own terms changed in the period has neither. */
  partyTerms(party: SiteCommissionParty): string {
    return commissionTermsLabel(party, 2) ?? 'Changed during the period';
  }
  partyBasis(party: SiteCommissionParty): string {
    return isPerTransaction(party) || party.commissionType == null ? '—' : basisLabel(party.basis);
  }

  /**
   * Charged transactions for a per-transaction party and eligible sales for a percentage one. A
   * party whose terms changed during the period (no type from the API) shows every measure the API
   * gave it, each labelled: the charged transactions when any sale was charged a fixed amount, and
   * the eligible sales - which for a fixed amount are the charged sales' value - so neither is lost.
   */
  partyMeasure(party: SiteCommissionParty): string {
    const transactions = `${party.chargedTransactionCount} transaction${party.chargedTransactionCount === 1 ? '' : 's'}`;
    if (isPerTransaction(party)) return transactions;
    if (party.commissionType == null) {
      const eligible = `${this.money(party.eligibleSales)} eligible sales`;
      return party.chargedTransactionCount > 0 ? `${transactions} charged · ${eligible}` : eligible;
    }
    return this.money(party.eligibleSales);
  }

  /** A site with one party or none reads as it did before issue #1421, with its Paid to label. */
  singlePaidTo(row: SiteCommissionRow): string { return this.partiesOf(row)[0]?.paidTo ?? SITE_PARTY_NAME; }
  singleTerms(row: SiteCommissionRow): string {
    const party = this.partiesOf(row)[0];
    return party ? this.partyTerms(party) : commissionTermsLabel(row, 2) ?? '—';
  }
  singleBasis(row: SiteCommissionRow): string {
    const party = this.partiesOf(row)[0];
    return isPerTransaction(party ?? row) ? '—' : row.basis;
  }
  singleMeasure(row: SiteCommissionRow): string {
    const party = this.partiesOf(row)[0];
    return party ? this.partyMeasure(party) : this.money(row.eligibleSales);
  }

  /**
   * Each set of terms a party was charged on, when it was charged on more than one (issue #1443):
   * "$0.10 per transaction from 01/12/2026 to 15/12/2026 · $1.00" - the amount, the dates of the
   * period it covered and **its own commission**, all from the API's own segments. A set of terms that
   * covered more than one stretch - a party back on an amount it was paid earlier - names every one of
   * them ("from 01/12/2026 to 10/12/2026 and from 21/12/2026 to 31/12/2026"), so no line ever reads as
   * covering days another amount charged. The page no longer reads the stored agreements to name them,
   * and calculates nothing: each figure here is a figure the report published.
   *
   * <para>A party charged on one set of terms over one unbroken stretch returns nothing, because its
   * single amount is already shown beside it and its commission is the party's own total - so a site
   * paid one agreement reads exactly as it did. One set of terms over *several* stretches does get its
   * line, because the amount beside the party cannot say which dates it covered and which it did
   * not.</para>
   */
  termSegmentLines(party: SiteCommissionParty | undefined): string[] {
    const segments = party?.segments ?? [];
    if (segments.length < 2 && (segments[0]?.ranges?.length ?? 0) < 2) return [];
    return segments.map(segment => this.segmentLine(segment));
  }

  /** The same lines for the single-party row of the summary table. */
  singleTermSegmentLines(row: SiteCommissionRow): string[] {
    return this.termSegmentLines(this.partiesOf(row)[0]);
  }

  private segmentLine(segment: SiteCommissionTermSegment): string {
    const terms = commissionTermsLabel(segment, 2) ?? '—';
    const covered = (segment.ranges ?? [])
      .map(range => `from ${displayDate(range.from)} to ${displayDate(range.to)}`)
      .join(' and ');
    return `${terms}${covered ? ` ${covered}` : ''} · ${this.money(segment.commissionDue)}`;
  }

  money(value: number): string { return new Intl.NumberFormat('en-AU', { style: 'currency', currency: 'AUD' }).format(value); }
  private date(value: Date): string { return `${value.getFullYear()}-${String(value.getMonth() + 1).padStart(2, '0')}-${String(value.getDate()).padStart(2, '0')}`; }

  /**
   * Today in the business's own time zone (issue #1273), as a local-midnight `Date` so the month,
   * quarter and financial-year arithmetic above - which only ever reads calendar fields back off it
   * - stays exactly as it was. Never the UTC date, which from midnight until the business's own UTC
   * offset has elapsed is still yesterday in a zone ahead of UTC (e.g. Sydney).
   */
  private businessToday(): Date {
    const { year, month, day } = todaysBusinessDate(this.businessTimeZone.timeZoneId);
    return new Date(year, month - 1, day);
  }
}
