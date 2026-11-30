import { CommonModule } from '@angular/common';
import { Component, OnDestroy } from '@angular/core';
import { RouterLink } from '@angular/router';
import { Subscription, catchError, combineLatest, distinctUntilChanged, map, of, startWith, switchMap } from 'rxjs';
import { AccessService, MemberAccessState } from '../../../access/access.service';
import { NavLink, adminNavGroup, navLinks, optionSwitchedOff } from '../../../layout/navigation';
import { RolePreviewService } from '../../../role-preview/role-preview.service';
import { PlatformDiagnosticsAccessService } from '../../../services/platform-diagnostics-access.service';
import { SalesHistoryReminderService } from '../../../services/sales-history-reminder.service';
import { ToastService } from '../../../services/toast.service';
import { SupportSessionService } from '../../../support-session/support-session.service';
import { IconComponent } from '../../shared/icon.component';

/** The route the reminder's "Import sales" opens. */
const IMPORTS_ROUTE = '/admin/imports';

/**
 * The menu's own declaration of the Imports destination, so the reminder is governed by exactly the
 * visibility key the menu and the Admin hub read for it, rather than by a copy of that key.
 */
const IMPORTS_ENTRY: NavLink | undefined = navLinks([adminNavGroup]).find((link) => link.route === IMPORTS_ROUTE);

/**
 * The Dashboard's "Import your Nayax sales history" reminder (issue #1354): one alert in the Needs
 * attention panel, shown to a business that has connected Nayax but never fully imported a Nayax
 * sales file, until it does or an Owner or Manager chooses "Don't remind me".
 *
 * <p>**Why it matters.** The sync only brings in recent sales; anything older reaches reports and
 * costing only through the sales file from Nayax Core, and nothing else tells a new business so.</p>
 *
 * <p>**Two halves decide it.** The server's `shown` is its eligibility - a Nayax connection, a plan
 * that includes the sales file import, no first import recorded and no dismissal recorded. This
 * component adds the checks that are about the person looking: they hold `Imports.Run` (the read is
 * not even made otherwise), the Imports menu destination is offered to them, and no support session
 * is active - a session is read-only and could not dismiss it anyway. A failed read shows nothing,
 * the same rule as the other attention alerts.</p>
 *
 * <p>**The menu's own visibility rule.** A destination switched off is withheld from every member
 * except the platform administrator, who keeps it with an `Off` pill - unless they are previewing a
 * business role, which is shown what that role would see. That is the rule `navigationFor` and the
 * Admin hub apply, read here from the same declaration, so this alert disappears for exactly the
 * people the Imports entry disappears for.</p>
 *
 * <p>**Dismissing is business-wide.** It hides the alert here as soon as the server accepts it; a
 * failed dismissal leaves it visible and says so in a toast. Other devices and members pick it up
 * the next time they load or refresh the Dashboard - nothing pushes or polls.</p>
 */
@Component({
  selector: 'app-sales-history-reminder-alert',
  standalone: true,
  imports: [CommonModule, RouterLink, IconComponent],
  // No box of its own: the Dashboard places it as one alert in its Needs attention grid.
  host: { class: 'contents' },
  template: `
    @if (isShown) {
      <output class="flex items-start gap-3 rounded-lg border border-rr-line bg-white p-3 font-rr" data-testid="sales-history-reminder">
        <span class="mt-0.5 shrink-0 text-rr-warn-text" aria-hidden="true"><app-icon name="upload" [size]="20" /></span>
        <span class="block min-w-0">
          <span class="block text-sm font-semibold text-rr-navy" data-testid="sales-history-reminder-title">Import your Nayax sales history</span>
          <span class="block text-sm text-rr-muted" data-testid="sales-history-reminder-detail">
            Syncing only brings in recent sales; import your sales file from Nayax Core to add older ones.
          </span>
          <span class="mt-2 flex flex-wrap items-center gap-x-4 gap-y-2 text-sm">
            <a routerLink="/admin/imports" class="font-semibold text-rr-navy underline" data-testid="sales-history-reminder-link">Import sales</a>
            <button
              type="button"
              class="font-semibold text-rr-muted underline disabled:opacity-60"
              data-testid="sales-history-reminder-dismiss"
              [disabled]="dismissing"
              (click)="dismiss()"
            >
              Don't remind me
            </button>
          </span>
        </span>
      </output>
    }
  `
})
export class SalesHistoryReminderAlertComponent implements OnDestroy {
  /** The server's eligibility, or `false` while nothing has been read, after a failed read and once dismissed. */
  private eligible = false;

  /** Whether a dismissal is in flight, so a second press does not send a second request. */
  dismissing = false;

  private readonly subscription: Subscription;
  private dismissal?: Subscription;

  constructor(
    private readonly reminder: SalesHistoryReminderService,
    private readonly toast: ToastService,
    access: AccessService,
    supportSession: SupportSessionService,
    diagnosticsAccess: PlatformDiagnosticsAccessService,
    rolePreview: RolePreviewService
  ) {
    // The platform administrator's exemption from the switch, decided as the Admin hub decides it:
    // the probe starts as "no" and a failed probe stays there, and a role preview withdraws it.
    const exemptFromSwitch$ = combineLatest([
      diagnosticsAccess.granted$.pipe(
        catchError(() => of(false)),
        startWith(false)
      ),
      rolePreview.active$.pipe(startWith(false))
    ]).pipe(
      map(([granted, previewing]) => granted && !previewing),
      distinctUntilChanged()
    );

    // The client-side answers are gates: while any of them refuses, no request is made and the
    // alert stays hidden. `switchMap` drops a read already in flight when a later answer refuses.
    this.subscription = combineLatest([
      access.allows('Imports.Run'),
      combineLatest([access.access$, exemptFromSwitch$]).pipe(
        map(([state, exempt]) => importsDestinationOffered(state, exempt)),
        distinctUntilChanged()
      ),
      supportSession.active$
    ])
      .pipe(
        switchMap(([allowed, offered, sessionActive]) =>
          allowed && offered && !sessionActive
            ? reminder.read().pipe(
                map((state) => state.shown),
                catchError(() => of(false))
              )
            : of(false)
        )
      )
      .subscribe((shown) => (this.eligible = shown));
  }

  ngOnDestroy(): void {
    this.subscription.unsubscribe();
    this.dismissal?.unsubscribe();
  }

  /** Whether the alert is on screen; the Dashboard counts it in Needs attention exactly when it is. */
  get isShown(): boolean {
    return this.eligible;
  }

  /** "Don't remind me": hides it once the server has recorded the dismissal for the business. */
  dismiss(): void {
    if (this.dismissing) {
      return;
    }

    this.dismissing = true;
    this.dismissal = this.reminder.dismiss().subscribe({
      next: () => {
        this.eligible = false;
        this.dismissing = false;
      },
      error: () => {
        this.dismissing = false;
        this.toast.error('The reminder could not be dismissed. Try again.');
      }
    });
  }
}

/**
 * Whether the Imports destination is offered to this viewer under the menu's visibility rule: not
 * switched off in the visibility the access answer carries, or switched off but the viewer is the
 * platform administrator the switch exempts. An answer that is not known hides nothing, which is
 * the fail-open rule `OptionVisibility` states for the menu itself.
 */
function importsDestinationOffered(state: MemberAccessState, exemptFromSwitch: boolean): boolean {
  if (state.status !== 'granted' || IMPORTS_ENTRY === undefined) {
    return true;
  }

  return exemptFromSwitch || !optionSwitchedOff(IMPORTS_ENTRY, state.access.optionVisibility);
}
