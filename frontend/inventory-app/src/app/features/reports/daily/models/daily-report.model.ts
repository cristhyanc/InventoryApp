import { NayaxProcessingFeeResult, ReportProviderAvailability, ReportQuality } from '../../shared/models/reporting.models';

export interface DailyRow {
  date: string; sales: number; grossSales?: number; cardSales?: number; cashSales?: number;
  quantity: number; costOfGoods?: number | null; partialCostOfGoods?: number; grossProfit?: number | null; transactionCount: number;
  averageSale?: number; isCogsComplete?: boolean; uncostedTransactionCount?: number;
  uncostedSalesAmount?: number; grossMarginPercent?: number | null;
  nayaxFeesExGst?: number; nayaxFeesIncludingGst?: number;
  importedReimbursement?: number;
  /** The imported net payout; null on a machine-filtered row ("Not comparable"), because Nayax's Total is account-level. */
  netReimbursement?: number | null;
  isReconciled?: boolean; reconciliationStatus?: string;
  /** Card sales less fees and fee GST, from the shared reimbursement rule (issue #1262). */
  expectedReimbursement?: number;
  /** Net payout less expected; null when no payout settles this day alone ("Period only" or "Pending") or the payout is not allocated to the selected machine ("Not comparable"). */
  reimbursementDifference?: number | null;
  completedTransactionCount?: number; pendingTransactionCount?: number;
  declinedOrCancelledTransactionCount?: number; refundedTransactionCount?: number;
  unknownStatusTransactionCount?: number;
  nayaxFeeSource?: string;
}
export interface DailyTotals {
  grossSales: number; cardSales: number; cashSales: number; quantity: number;
  costOfGoods?: number | null; partialCostOfGoods?: number; grossProfit?: number | null; transactionCount: number; averageSale: number;
  isCogsComplete: boolean; uncostedTransactionCount: number; uncostedSalesAmount: number;
  grossMarginPercent?: number | null; nayaxFeesExGst: number; nayaxFeesIncludingGst: number;
  importedReimbursement: number;
  /** Null when the report is filtered to a machine: Nayax's net Total is not allocated to machines. */
  netReimbursement: number | null;
  nayaxProcessingFees?: NayaxProcessingFeeResult;
}
export interface DailyReport {
  from: string; to: string; rows: DailyRow[]; dataQuality: ReportQuality; totals?: DailyTotals;
  /**
   * How well recorded provider coverage accounts for this period (issue #731). `sales` governs gross
   * sales, the card/cash split, the counts, cost of goods, gross profit and the margin; `fees`
   * governs the imported reimbursement and the net reimbursement; `combined` governs the
   * reconciliation status, which compares the two. Optional because an older API response does not
   * carry it.
   */
  providerAvailability?: ReportProviderAvailability;
}
