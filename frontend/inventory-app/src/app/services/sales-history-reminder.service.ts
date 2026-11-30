import { HttpClient } from '@angular/common/http';
import { Injectable } from '@angular/core';
import { Observable } from 'rxjs';
import { ConfigService } from './config.service';

/**
 * `GET api/imports/sales-history-reminder` (issue #1354): whether the server considers the
 * business eligible for the "Import your Nayax sales history" reminder, and when each of the two
 * facts it is decided on was recorded. Who recorded them stays on the server.
 */
export interface SalesHistoryReminderState {
  /**
   * The server's eligibility alone: a Nayax connection, a plan that includes the sales file import,
   * no first sales import recorded and no dismissal recorded. The Dashboard adds its own checks.
   */
  shown: boolean;

  /** When the business's first fully successful sales file import finished, or `null`. */
  firstSalesImportAtUtc: string | null;

  /** When an Owner or Manager dismissed the reminder for the business, or `null`. */
  dismissedAtUtc: string | null;
}

/** The Dashboard's sales history reminder read and its "Don't remind me" (issue #1354). */
@Injectable({ providedIn: 'root' })
export class SalesHistoryReminderService {
  private get url(): string {
    return `${this.config.apiBaseUrl.replace(/\/$/, '')}/imports/sales-history-reminder`;
  }

  constructor(private readonly http: HttpClient, private readonly config: ConfigService) {}

  read(): Observable<SalesHistoryReminderState> {
    return this.http.get<SalesHistoryReminderState>(this.url);
  }

  /** Dismisses the reminder for the whole business. A repeat is a successful no-op. */
  dismiss(): Observable<void> {
    return this.http.post<void>(`${this.url}/dismiss`, null);
  }
}
