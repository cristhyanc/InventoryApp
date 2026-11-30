import { Component, DestroyRef, OnInit, inject } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { ConnectionStatusService } from './connection-status.service';

/** The one sentence the offline banner shows (issue #1391, decision D5). */
export const OFFLINE_BANNER_MESSAGE = "You're offline. Reconnect to continue using Restockroo.";

/**
 * The offline connection indicator (issue #1391): a compact, non-modal strip in the signed-in
 * shell's sticky header that says the device reports it is offline.
 *
 * The polite live region is always on the page and only its contents change, so a screen reader
 * announces the sentence when the device goes offline (a region inserted together with its text is
 * often not announced at all). The state is said in words, never by colour alone, and the strip
 * takes its own row in the header's normal flow, so it pushes the page down rather than covering a
 * control or another banner.
 *
 * When the connection comes back the strip simply disappears: no navigation, no reload, no
 * resubmission and no "back online" or "saved" message, because a write that failed or is
 * uncertain keeps its own error handling and must never look successful because of this banner.
 * What the operator typed stays where it is, because nothing here touches the page.
 */
@Component({
  selector: 'app-offline-banner',
  standalone: true,
  template: `
    <div role="status" aria-live="polite" aria-atomic="true" data-testid="offline-banner-region">
      @if (offline) {
        <p class="offline-banner" data-testid="offline-banner">
          {{ message }}
        </p>
      }
    </div>
  `,
  styles: [
    `
      .offline-banner {
        margin: 0;
        padding: 0.5rem 1rem;
        /* The design system's warning pair (md-warning, md-warning-text in tailwind.config.js), the
           one the warning alert uses, but with the 15% tint pre-mixed onto white: the strip sits in
           the sticky header, so a translucent background would let the page scroll through it.
           #8A4B00 on #FEEED9 is about 6.5:1. */
        background-color: #feeed9;
        border-bottom: 1px solid #fb8c00;
        color: #8a4b00;
        font-size: 0.875rem;
        font-weight: 500;
        line-height: 1.25rem;
        text-align: center;
        overflow-wrap: anywhere;
      }
    `
  ]
})
export class OfflineBannerComponent implements OnInit {
  readonly message = OFFLINE_BANNER_MESSAGE;
  offline = false;

  private readonly connection = inject(ConnectionStatusService);
  private readonly destroyRef = inject(DestroyRef);

  ngOnInit(): void {
    this.connection.online$
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe((online) => (this.offline = !online));
  }
}
