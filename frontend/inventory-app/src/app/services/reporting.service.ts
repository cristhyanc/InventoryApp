import { Injectable } from '@angular/core';
import { HttpClient, HttpParams } from '@angular/common/http';
import { Observable } from 'rxjs';
import { ConfigService } from './config.service';
import {
  NayaxProcessingFeeResult, ReportQuality, ReportingFilter,
} from '../features/reports/shared/models/reporting.models';
import { BookkeepingReport } from '../features/reports/bookkeeping/models/bookkeeping-report.model';
import { DashboardReport } from '../features/reports/dashboard/models/dashboard-report.model';
import { DailyReport, DailyRow, DailyTotals } from '../features/reports/daily/models/daily-report.model';
import {
  ReconciliationPeriod, ReconciliationReport, ReconciliationTotals,
} from '../features/reports/reconciliation/models/reconciliation-report.model';
import { MachineReport, MachineRow } from '../features/reports/machine-profitability/models/machine-report.model';
import { ProductReport, ProductRow } from '../features/reports/product-profitability/models/product-report.model';
import { GstReport } from '../features/reports/gst/models/gst-report.model';
import { GstBasSummary } from '../features/reports/gst/models/gst-bas-summary.model';
import {
  TransactionSalesFilter, TransactionSalesFilterOption, TransactionSalesReport,
  TransactionSalesRow, TransactionSalesTotals,
} from '../features/reports/transactions/models/transaction-sales-report.model';

export type {
  ReportAvailability, ReportAvailabilityState, ReportProviderAvailability,
} from '../features/reports/shared/models/reporting.models';
export {
  ReportingFilter, ReportQuality, NayaxProcessingFeeResult,
  BookkeepingReport, DashboardReport, DailyRow, DailyTotals, DailyReport,
  ReconciliationPeriod, ReconciliationTotals, ReconciliationReport,
  MachineRow, MachineReport, ProductRow, ProductReport, GstReport, GstBasSummary,
  TransactionSalesFilter, TransactionSalesFilterOption, TransactionSalesRow, TransactionSalesTotals, TransactionSalesReport,
};

export interface SiteCommissionMachine { machineId: number; machineName: string; transactionCount: number; grossSales: number; cardSales: number; cashSales: number; eligibleSales: number; commissionDue: number; }
export interface SiteCommissionProduct { productName: string; totalVends: number; totalSales: number; }
/**
 * A site's commission for the requested period. It states what the period's sales earned the site
 * and nothing about payment (issue #1251): the application does not record commission payments, so
 * there is no paid, outstanding, status or due-date figure to be read as a settled balance.
 */
export interface SiteCommissionRow {
  siteId: number; siteName: string; periodStart: string; periodEnd: string; frequency: string; basis: string; grossSales: number; cardSales: number; cashSales: number; eligibleSales: number;
  /** Null for a per-transaction agreement (issue #1420). */
  commissionRate: number | null;
  commissionDue: number; machines: SiteCommissionMachine[]; products: SiteCommissionProduct[]; dataQuality?: string;
  /** The displayed agreement's type, `0` percentage or `1` per transaction (issue #1420). */
  commissionType?: number;
  amountPerTransaction?: number | null;
  chargedTransactionCount?: number;
  /**
   * What each party is owed (issue #1421), the site itself first. `commissionDue` is their sum.
   * Absent on an older response.
   */
  parties?: SiteCommissionParty[];
}
/**
 * One set of a party's own terms within the period, with what those terms charged (issue #1443).
 * A party's `commissionDue` is the sum of its segments, and a party with one set of terms has exactly
 * one segment carrying that party's own figures. `ranges` is every stretch of the period these terms
 * covered, clamped to the report's own period - a party that returned to an amount it was paid earlier
 * carries two of them under that one amount, so no date another amount charged is ever inside one.
 */
export interface SiteCommissionTermSegment {
  commissionType: number;
  commissionRate?: number | null;
  basis?: number | null;
  amountPerTransaction?: number | null;
  ranges?: SiteCommissionTermDateRange[];
  eligibleSales: number;
  chargedTransactionCount: number;
  commissionDue: number;
}
/** One unbroken stretch of dates one set of terms covered, both ends inclusive (issue #1443). */
export interface SiteCommissionTermDateRange {
  from: string;
  to: string;
}
/**
 * One party's share of a site's commission for the period (issue #1421). A party whose own terms
 * changed during the period carries no type, rate or amount, because no single one describes it -
 * `segments` is where each of its sets of terms and their own commission are read (issue #1443).
 */
export interface SiteCommissionParty {
  paidTo: string;
  commissionType?: number | null;
  commissionRate?: number | null;
  basis?: number | null;
  amountPerTransaction?: number | null;
  eligibleSales: number;
  chargedTransactionCount: number;
  commissionDue: number;
  isComplete?: boolean;
  hasConfigurationGap?: boolean;
  hasOverlap?: boolean;
  dataQuality?: string | null;
  /**
   * This party's commission split by the terms it was charged on, earliest first (issue #1443);
   * absent on an older response. `commissionDue` is their sum.
   */
  segments?: SiteCommissionTermSegment[];
}
/**
 * The site commission report, which carries its own availability answer rather than a coverage
 * state (issue #731). A site is known only from the live Nayax machine fleet, so when the provider
 * is not usable there is nothing to calculate: the API answers `200` with `isAvailable: false` and
 * an empty row list that must never be read as "no site is owed anything".
 */
export interface SiteCommissionReport {
  from: string; to: string; rows: SiteCommissionRow[];
  /** Absent on an older response, which only ever returned an available report. */
  isAvailable?: boolean;
  /** `NayaxNotConnected` or `PermissionNotGranted`; a code to branch on, never a sentence to show. */
  unavailableReason?: string | null;
  /** The one sentence that explains an unavailable report. */
  unavailableDetail?: string | null;
}
/**
 * A site commission agreement as the API stores it. Since issue #1420 it is a percentage of sales
 * (`commissionType` 0, with a rate and basis) or a fixed amount per transaction (`commissionType` 1,
 * with `amountPerTransaction` and neither a rate nor a basis); a body that names no type is a
 * percentage one. Since issue #1421 `paidTo` names the party it is paid to; blank is the site.
 */
export interface SiteCommissionAgreement {
  id?: number; siteId: number; effectiveFrom: string; effectiveTo?: string | null;
  commissionRate?: number | null; frequency: number; basis?: number | null; paymentDueDaysAfterPeriodEnd?: number | null;
  commissionType?: number; amountPerTransaction?: number | null; paidTo?: string | null;
}
export interface SaleCostingBackfillResult {
  costedCount: number;
  legacyEstimatedCount: number;
  pendingCount: number;
  errorCount: number;
  alreadyFinalizedCount: number;
  dryRun: boolean;
}
export interface NayaxCostBackfillResult {
  salesReviewed: number;
  salesWithNayaxCost: number;
  salesWouldBeCosted: number;
  salesAlreadyCosted: number;
  salesStillPending: number;
  invalidCostRows: number;
  errorRows: number;
  dryRun: boolean;
}

@Injectable({ providedIn: 'root' })
export class ReportingService {
  private get baseUrl(): string { return `${this.config.apiBaseUrl.replace(/\/$/, '')}/reports`; }
  constructor(private http: HttpClient, private config: ConfigService) {}

  dashboard(filter: ReportingFilter): Observable<DashboardReport> { return this.http.get<DashboardReport>(`${this.baseUrl}/dashboard`, { params: this.params(filter) }); }
  bookkeeping(filter: ReportingFilter): Observable<BookkeepingReport> { return this.http.get<BookkeepingReport>(`${this.baseUrl}/bookkeeping`, { params: this.params(filter) }); }
  daily(filter: ReportingFilter): Observable<DailyReport> { return this.http.get<DailyReport>(`${this.baseUrl}/daily`, { params: this.params(filter) }); }
  reconciliation(filter: ReportingFilter): Observable<ReconciliationReport> { return this.http.get<ReconciliationReport>(`${this.baseUrl}/reconciliation`, { params: this.params(filter) }); }
  machines(filter: ReportingFilter): Observable<MachineReport> { return this.http.get<MachineReport>(`${this.baseUrl}/machine-profitability`, { params: this.params(filter) }); }
  products(filter: ReportingFilter): Observable<ProductReport> { return this.http.get<ProductReport>(`${this.baseUrl}/product-profitability`, { params: this.params(filter) }); }
  transactions(filter: TransactionSalesFilter): Observable<TransactionSalesReport> {
    return this.http.get<TransactionSalesReport>(`${this.baseUrl}/transactions`, { params: this.params(filter) });
  }
  siteCommissions(filter: ReportingFilter, siteId?: number | null): Observable<SiteCommissionReport> {
    let params = this.params(filter);
    if (siteId != null) params = params.set('siteId', siteId);
    return this.http.get<SiteCommissionReport>(`${this.config.apiBaseUrl.replace(/\/$/, '')}/site-commissions`, { params });
  }
  saveSiteCommissionAgreement(agreement: SiteCommissionAgreement): Observable<SiteCommissionAgreement> {
    return this.http.post<SiteCommissionAgreement>(`${this.config.apiBaseUrl.replace(/\/$/, '')}/site-commissions/agreements`, agreement);
  }
  siteCommissionAgreements(): Observable<SiteCommissionAgreement[]> {
    return this.http.get<SiteCommissionAgreement[]>(`${this.config.apiBaseUrl.replace(/\/$/, '')}/site-commissions/agreements`);
  }
  /**
   * Ends one agreement on a date (issue #1254), so a site's rate can change without a database
   * edit. The body carries the end date and nothing else: a rate or a start date is not editable,
   * and which agreement is being ended is the route.
   */
  endSiteCommissionAgreement(agreementId: number, endDate: string): Observable<SiteCommissionAgreement> {
    const base = this.config.apiBaseUrl.replace(/\/$/, '');
    return this.http.post<SiteCommissionAgreement>(
      `${base}/site-commissions/agreements/${agreementId}/end`,
      { endDate }
    );
  }
  gst(filter: ReportingFilter): Observable<GstReport> { return this.http.get<GstReport>(`${this.baseUrl}/gst`, { params: this.params(filter) }); }
  /**
   * The GST and BAS summary Bookkeeping shows for a GST-registered business (issue #1318). The
   * registration gate and the machine-filter rule are both the server's, so this is called for
   * every period and the response's own `status` says what to render.
   */
  gstBasSummary(filter: ReportingFilter): Observable<GstBasSummary> {
    return this.http.get<GstBasSummary>(`${this.baseUrl}/gst/bas-summary`, { params: this.params(filter) });
  }

  backfillSaleCosts(dryRun = true, force = false): Observable<SaleCostingBackfillResult> {
    const url = `${this.config.apiBaseUrl.replace(/\/$/, '')}/sale-costing/backfill`;
    return this.http.post<SaleCostingBackfillResult>(url, null, {
      params: { dryRun, force }
    });
  }

  backfillNayaxSaleCosts(dryRun = true): Observable<NayaxCostBackfillResult> {
    const action = dryRun ? 'dry-run' : 'apply';
    const url = `${this.config.apiBaseUrl.replace(/\/$/, '')}/sale-costing/nayax-cost-backfill/${action}`;
    return this.http.post<NayaxCostBackfillResult>(url, null);
  }

  export(report: string, format: 'csv' | 'xlsx', filter: ReportingFilter | TransactionSalesFilter): Observable<Blob> {
    return this.http.get(`${this.baseUrl}/${report}/export`, { params: this.params(filter).set('format', format), responseType: 'blob' });
  }

  private params(filter: ReportingFilter | TransactionSalesFilter): HttpParams {
    let params = new HttpParams();
    if (filter.from) params = params.set('from', filter.from);
    if (filter.to) params = params.set('to', filter.to);
    if (filter.machineId != null) params = params.set('machineId', filter.machineId);
    if ('financialYear' in filter && filter.financialYear) params = params.set('financialYear', filter.financialYear);
    if ('siteId' in filter && filter.siteId != null) params = params.set('siteId', filter.siteId);
    if ('productId' in filter && filter.productId != null) params = params.set('productId', filter.productId);
    if ('paymentType' in filter && filter.paymentType) params = params.set('paymentType', filter.paymentType);
    if ('status' in filter && filter.status) params = params.set('status', filter.status);
    if ('cogsStatus' in filter && filter.cogsStatus) params = params.set('cogsStatus', filter.cogsStatus);
    if ('search' in filter && filter.search) params = params.set('search', filter.search);
    if ('page' in filter && filter.page != null) params = params.set('page', filter.page);
    if ('pageSize' in filter && filter.pageSize != null) params = params.set('pageSize', filter.pageSize);
    if ('sortBy' in filter && filter.sortBy) params = params.set('sortBy', filter.sortBy);
    if ('sortDescending' in filter && filter.sortDescending != null) params = params.set('sortDescending', filter.sortDescending);
    return params;
  }
}
