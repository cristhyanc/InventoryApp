import { Component } from '@angular/core';
import { CommonModule } from '@angular/common';
import { ActivatedRoute } from '@angular/router';
import { Observable } from 'rxjs';
import { MachineService } from '../../services/machine.service';
import { ProviderAvailabilityService } from '../../provider/provider-availability.service';
import { ReportingFilter, ReportingService, ReconciliationReport } from '../../services/reporting.service';
import { BusinessTimeZoneService } from '../../formatting/business-time-zone.service';
import { ReportPageBase } from './report-page.base';
import { ReportFiltersComponent } from './report-filters.component';
import { IconComponent } from '../shared/icon.component';

@Component({ selector: 'app-reconciliation-report', standalone: true, imports: [CommonModule, ReportFiltersComponent, IconComponent], template: `
<div class="page">
  <header class="page-header">
    <h1 class="page-title">Nayax Reconciliation</h1>
    <div class="page-actions">
      <button type="button" class="btn btn-sm btn-secondary" (click)="export('csv','reconciliation')"><app-icon name="download" [size]="18" />Export CSV</button>
      <button type="button" class="btn btn-sm btn-secondary" (click)="export('xlsx','reconciliation')"><app-icon name="download" [size]="18" />Export XLSX</button>
    </div>
  </header>
  <app-report-filters [from]="from" [to]="to" [machineId]="machineId" [machines]="machines" [machinesError]="machinesError" [period]="period" (fromChange)="from=$event" (toChange)="to=$event" (machineChange)="machineId=$event" (periodChange)="selectPeriod($event)" (apply)="load()" />
  @if (loading) { <div class="card"><div class="card-body text-center"><span class="value-muted">Loading report...</span></div></div> }
  @else if (error) { <div class="alert alert-danger">{{ error }}</div> }
  @else if (report) {
    @if (providerNotice(); as notice) {
      <div class="alert alert-warning" role="status" data-testid="provider-availability">
        <p class="alert-title">{{ notice.title }}</p>
        <p>{{ notice.detail }}</p>
      </div>
    }
    @if (quality().length) { <div class="alert alert-warning" data-testid="data-quality-notes"><p class="alert-title">Data quality notes</p><ul class="list-disc pl-5">@for (note of quality(); track note) {<li>{{ note }}</li>}</ul></div> }
    <section class="grid gap-4 md:grid-cols-3">
      <div class="card card-body"><p class="stat-card-label">Total Vending Sales</p><strong class="text-md-stat-value text-md-gray-800" data-testid="total-vending-sales">{{ moneyOrState(report.totalVendingSales, salesState()) }}</strong><div class="mt-2 value-muted">Card {{ moneyOrState(report.cardSales, salesState()) }} · Cash {{ moneyOrState(report.cashSales, salesState()) }}<br>{{ countOrState(report.totalTransactionCount, salesState()) }} transactions</div>@if (availabilityBadge(salesState()); as badge) {<p class="value-muted" data-testid="sales-availability">{{ badge }}</p>}</div>
      <div class="card card-body"><p class="stat-card-label">Card Sales Reconciliation</p><div class="mt-1">Recorded card sales <strong>{{ moneyOrState(report.cardTransactionSales, salesState()) }}</strong></div><div>Nayax reported gross <strong data-testid="nayax-reported-gross">{{ moneyOrState(report.nayaxReportedGrossCardSales, feeState()) }}</strong></div><div>Difference <strong data-testid="gross-difference">{{ moneyOrState(report.grossDifference, combinedState()) }}</strong></div>@if ((report.notYetReimbursedCardSales ?? 0) !== 0) {<div data-testid="not-yet-reimbursed">Not yet reimbursed <strong>{{ moneyOrState(report.notYetReimbursedCardSales, salesState()) }}</strong></div>}@if ((report.partlyCoveredPayoutCardSales ?? 0) !== 0) {<div data-testid="partly-covered-payout-sales">In a payout that extends past these dates <strong>{{ moneyOrState(report.partlyCoveredPayoutCardSales, salesState()) }}</strong></div>}<span class="badge mt-2 inline-block" [ngClass]="statusClass(report.grossStatus)">{{ report.grossStatus }}</span>@if (availabilityBadge(feeState()); as badge) {<p class="value-muted" data-testid="fees-availability">{{ badge }}</p>}</div>
      <div class="card card-body"><p class="stat-card-label">Nayax Settlement Reconciliation</p><div class="mt-1">Expected net <strong>{{ moneyOrState(report.expectedNetReimbursement, combinedState()) }}</strong></div><div>Actual net reimbursement <strong>{{ moneyOrState(report.actualNetReimbursement, feeState()) }}</strong></div><div>Difference <strong>{{ moneyOrState(report.settlementDifference, combinedState()) }}</strong></div><span class="badge mt-2 inline-block" [ngClass]="statusClass(report.settlementStatus)">{{ report.settlementStatus }}</span></div>
    </section>
    <div class="card overflow-x-auto sm:-mx-6"><table class="table min-w-[1120px] xl:min-w-0"><thead class="table-head"><tr><th scope="col" class="table-cell px-2">Period</th><th scope="col" class="table-cell px-2">Vending sales</th><th scope="col" class="table-cell px-2">Card sales</th><th scope="col" class="table-cell px-2">Nayax gross card</th><th scope="col" class="table-cell px-2">Gross difference</th><th scope="col" class="table-cell px-2">Fees (ex GST)</th><th scope="col" class="table-cell px-2">Fee GST</th><th scope="col" class="table-cell px-2">Other fees</th><th scope="col" class="table-cell px-2">Expected net</th><th scope="col" class="table-cell px-2">Actual net</th><th scope="col" class="table-cell px-2">Settlement</th><th scope="col" class="table-cell px-2">Status</th></tr></thead><tbody>
    @for (row of report.periodRows; track row.from + row.to) { <tr class="table-row"><td class="table-cell px-2">{{ row.from | date:'dd/MM/yyyy' }} – {{ row.to | date:'dd/MM/yyyy' }}<div class="value-muted break-words">{{ row.payoutDate ? ('Payout ' + (row.payoutDate | date:'dd/MM/yyyy')) : 'Payout pending' }}</div></td><td class="table-cell px-2">{{ moneyOrState(row.totalVendingSales, salesState()) }}<div class="value-muted break-words">{{ countOrState(row.totalTransactionCount, salesState()) }} transactions · {{ countOrState(row.cashTransactionCount, salesState()) }} cash</div></td><td class="table-cell px-2">{{ moneyOrState(row.cardTransactionSales, salesState()) }}<div class="value-muted break-words">{{ countOrState(row.cardTransactionCount, salesState()) }} card transactions</div></td><td class="table-cell px-2">{{ moneyOrState(row.nayaxReportedGrossCardSales, feeState()) }}<div class="value-muted break-words">{{ countOrState(row.nayaxReportedCardTransactionCount, feeState()) }} transactions</div></td><td class="table-cell px-2">{{ moneyOrState(row.grossDifference, combinedState()) }}<span class="badge" [ngClass]="statusClass(row.grossStatus)">{{ row.grossStatus }}</span></td><td class="table-cell px-2">{{ moneyOrState(row.processingFeesExGst, feeState()) }}</td><td class="table-cell px-2">{{ moneyOrState(row.feeGst, feeState()) }}</td><td class="table-cell px-2">{{ moneyOrState(row.otherFees, feeState()) }}</td><td class="table-cell px-2">{{ moneyOrState(row.expectedNetReimbursement, combinedState()) }}</td><td class="table-cell px-2">{{ moneyOrState(row.actualNetReimbursement, feeState()) }}</td><td class="table-cell px-2">{{ moneyOrState(row.settlementDifference, combinedState()) }}<span class="badge" [ngClass]="statusClass(row.settlementStatus)">{{ row.settlementStatus }}</span></td><td class="table-cell px-2 font-semibold"><span class="badge" [ngClass]="statusClass(row.status)">{{ row.status }}</span></td></tr> }
    </tbody>@if (report.totals) { <tfoot><tr class="table-row bg-md-gray-100 font-semibold"><td class="table-cell px-2">Total</td><td class="table-cell px-2">{{ moneyOrState(report.totals.totalVendingSales, salesState()) }}</td><td class="table-cell px-2">{{ moneyOrState(report.totals.cardTransactionSales, salesState()) }}</td><td class="table-cell px-2">{{ moneyOrState(report.totals.nayaxReportedGrossCardSales, feeState()) }}</td><td class="table-cell px-2">{{ moneyOrState(report.totals.grossDifference, combinedState()) }}</td><td class="table-cell px-2">{{ moneyOrState(report.totals.processingFeesExGst, feeState()) }}</td><td class="table-cell px-2">{{ moneyOrState(report.totals.feeGst, feeState()) }}</td><td class="table-cell px-2">{{ moneyOrState(report.totals.otherFees, feeState()) }}</td><td class="table-cell px-2">{{ moneyOrState(report.totals.expectedNetReimbursement, combinedState()) }}</td><td class="table-cell px-2">{{ moneyOrState(report.totals.actualNetReimbursement, feeState()) }}</td><td class="table-cell px-2">{{ moneyOrState(report.totals.settlementDifference, combinedState()) }}</td><td class="table-cell px-2"><span class="badge" [ngClass]="statusClass(report.totals.status)">{{ report.totals.status }}</span></td></tr></tfoot> }</table></div>
    <div class="card card-body"><div class="grid gap-3 md:grid-cols-5"><div>Processing fees ex GST<strong class="block">{{ moneyOrState(report.processingFeesExGst, feeState()) }}</strong></div><div>Fee GST<strong class="block">{{ moneyOrState(report.feeGst, feeState()) }}</strong></div><div>Other fees<strong class="block">{{ moneyOrState(report.otherFees, feeState()) }}</strong></div><div>Adjustments<strong class="block">{{ money(report.adjustments) }} <span class="font-normal value-muted">{{ report.adjustmentsSupported ? '' : '(unsupported)' }}</span></strong>@if (!report.adjustmentsSupported) {<p class="value-muted" data-testid="adjustments-assumption">Reimbursement adjustments are not imported; this calculation assumes $0.00.</p>}</div><div>Overall status<strong class="block"><span class="badge" [ngClass]="statusClass(report.status)">{{ report.status }}</span></strong></div></div></div>
    @if (excludedTransactions(report).length) {
      <section class="card" data-testid="excluded-transactions">
        <div class="card-header"><h2 class="card-title">Transactions excluded from completed sales</h2></div>
        <div class="card-body">
          <ul class="list-disc pl-5 value-muted">
            @for (entry of excludedTransactions(report); track entry[0]) {<li>{{ entry[0] }}: {{ entry[1] }}</li>}
          </ul>
        </div>
        <div class="card-footer">Only approved, completed transactions are reconciled against a Nayax payout. These are the other outcomes recorded for this range.</div>
      </section>
    }
    <details class="card card-body" data-testid="calculation-help">
      <summary class="card-title cursor-pointer">How this report is calculated</summary>
      <div class="space-y-3 pt-3">
        <p>This report compares the recorded card sales of completed Nayax transactions with the gross card amount Nayax reported, and the expected net reimbursement with the amount Nayax actually transferred. Cash sales are business revenue but are outside the Nayax cashless settlement, so they are shown separately and never reconciled against a payout.</p>
        <p>A period row is an imported reimbursement's own coverage dates, not its payout date, and a reimbursement is matched only when its coverage dates fall entirely inside the requested range. An overlapping or partial reimbursement is left unmatched rather than attributed to a period it does not cover.</p>
        <p>The expected net reimbursement is the recorded card sales less processing fees, other fees, fee GST and adjustments, and it is compared with the imported payout total as the net amount Nayax paid. The settlement difference is actual less expected, so a negative difference means Nayax paid less than expected. This is the same rule the Daily and Bookkeeping reports use, so a reimbursed day or period has the same status in all three. Because the expectation is built from the recorded card sales, a difference between those and the gross Nayax reported stays visible here as a gross difference.</p>
        <p>Gross and settlement comparisons are reconciled when the difference is within $0.01; a larger difference is reported as a mismatch, and a period whose data is not yet final stays pending or provisional.</p>
        <p>The totals compare only the matched payout periods. Card sales on dates no imported payout covers are shown as not yet reimbursed, and card sales inside a payout that also settles days outside the selected dates are shown separately; neither is counted as a difference.</p>
        <p>Processing fees, other fees and fee GST come from the imported reimbursement's own fee rows, kept separate as ex-GST, GST and GST-inclusive amounts. Reimbursement adjustments are not part of the imported model, so every adjustment here is an assumed $0.00 rather than a verified one.</p>
        <p>Where a report is filtered to one machine, imported fees remain account-level amounts and are not allocated to that machine.</p>
      </div>
    </details>
  }
</div>
` })
export class ReconciliationReportComponent extends ReportPageBase<ReconciliationReport> {
  constructor(route: ActivatedRoute, reports: ReportingService, machines: MachineService, provider: ProviderAvailabilityService, businessTimeZone: BusinessTimeZoneService) { super(route, reports, machines, provider, businessTimeZone); }
  request(filter: ReportingFilter): Observable<ReconciliationReport> { return this.reports.reconciliation(filter); }
  /**
   * The non-completed transaction counts the API reported for this range and machine scope
   * (issue #477), shown as neutral scope information. Pending, refunded and cancelled/declined rows
   * are ordinary Nayax payment outcomes, so they are never presented as errors to repair; the two
   * genuine problems - an unrecognised status ID and no status ID at all - also appear in the API's
   * own conditional data-quality notes, and are listed here only to account for every row. Pending
   * rows keep their reconciliation significance through those notes and the period status badges.
   */
  excludedTransactions(report: ReconciliationReport): [string, number][] {
    const counts: [string, number][] = [
      ['Pending', report.pendingTransactionCount ?? 0],
      ['Refunded', report.refundedTransactionCount ?? 0],
      ['Cancelled or declined', report.declinedOrCancelledTransactionCount ?? 0],
      ['Unrecognised status', report.unknownStatusTransactionCount ?? 0],
      ['No status recorded', report.missingStatusTransactionCount ?? 0]
    ];
    return counts.filter(entry => entry[1] > 0);
  }
  statusClass(status: string): string {
    if (status === 'Reconciled') return 'badge-success';
    if (status === 'Mismatch') return 'badge-danger';
    return 'badge-warning';
  }

  /**
   * The single banner that says this period's provider figures are not a measured zero (issue
   * #731). The adjustments assumption keeps its own note: it is a statement about the calculation,
   * not about coverage.
   */
  providerNotice(): { title: string; detail: string } | null {
    if (!this.providerIncomplete()) return null;
    return {
      title: 'Incomplete: provider data does not cover this whole period.',
      detail: 'A difference of $0.00 between two sides that were never both measured is not a reconciled period. '
        + 'The recorded sales follow the sales state, the Nayax-reported gross, the fees and the net reimbursement '
        + 'follow the imported settlement state, and every difference follows the weaker of the two.'
    };
  }
}
