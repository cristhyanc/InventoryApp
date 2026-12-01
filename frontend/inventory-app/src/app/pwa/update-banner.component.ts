import { Component, DestroyRef, OnInit, inject } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { AppUpdatePrompt, AppUpdateService } from './app-update.service';

/** The sentences the update banner shows (issue #1388). */
export const UPDATE_BANNER_MESSAGES = {
  ready: 'A new version of Restockroo is ready.',
  unrecoverable: "This version of Restockroo can't keep running. Reload to get the latest version.",
  saving: 'Saving… the update will be ready when this finishes.',
  checkLastChange: 'Check that your last change was saved before reloading.'
} as const;

/**
 * The "new version" banner (issue #1388): a non-blocking strip in the shell that offers a reload
 * once the service worker has a new version ready, or asks for one when the running version cannot
 * continue. It never reloads by itself; the Reload button asks `AppUpdateService`, which applies the
 * safe reload gate (no reload while a change is being saved, and one extra tap after a write that
 * may not have been saved).
 *
 * The polite live region is always on the page and only its text changes, so a screen reader
 * announces each new sentence. The button sits outside it, in the normal tab order, and the strip
 * takes its own row, so it never covers the offline strip, the user control or the page.
 */
@Component({
  selector: 'app-update-banner',
  standalone: true,
  template: `
    <div [class.update-banner]="prompt !== null" data-testid="update-banner">
      <p class="update-banner-text" role="status" aria-live="polite" aria-atomic="true" data-testid="update-banner-message">
        @if (prompt) {
          <span>{{ message }}</span>
          @if (prompt.confirmingUncertainWrite && !prompt.saving) {
            <span class="update-banner-warning" data-testid="update-banner-check-last-change">{{ messages.checkLastChange }}</span>
          }
        }
      </p>
      @if (prompt) {
        <button
          type="button"
          class="btn btn-primary btn-sm shrink-0"
          data-testid="update-banner-reload"
          [disabled]="prompt.saving"
          (click)="reload()"
        >
          {{ prompt.confirmingUncertainWrite && !prompt.saving ? 'Reload anyway' : 'Reload' }}
        </button>
      }
    </div>
  `,
  styles: [
    `
      .update-banner {
        display: flex;
        flex-wrap: wrap;
        align-items: center;
        justify-content: center;
        gap: 0.5rem 0.75rem;
        padding: 0.5rem 1rem;
        /* The design system's info pair (md-info, md-info-text in tailwind.config.js), the one the
           info alert uses, with its 15% tint pre-mixed onto white: the strip sits in the sticky
           header, so a translucent background would let the page scroll through it.
           #1557B0 on #DDEAFB is about 5.6:1. */
        background-color: #ddeafb;
        border-bottom: 1px solid #1a73e8;
        color: #1557b0;
      }

      .update-banner-text {
        margin: 0;
        display: flex;
        flex-direction: column;
        font-size: 0.875rem;
        font-weight: 500;
        line-height: 1.25rem;
        text-align: center;
        overflow-wrap: anywhere;
        min-width: 0;
      }

      .update-banner-warning {
        font-weight: 600;
      }
    `
  ]
})
export class UpdateBannerComponent implements OnInit {
  readonly messages = UPDATE_BANNER_MESSAGES;
  prompt: AppUpdatePrompt | null = null;

  private readonly updates = inject(AppUpdateService);
  private readonly destroyRef = inject(DestroyRef);

  get message(): string {
    if (this.prompt === null) {
      return '';
    }
    if (this.prompt.saving) {
      return UPDATE_BANNER_MESSAGES.saving;
    }
    return UPDATE_BANNER_MESSAGES[this.prompt.kind];
  }

  ngOnInit(): void {
    this.updates.prompt$.pipe(takeUntilDestroyed(this.destroyRef)).subscribe((prompt) => (this.prompt = prompt));
  }

  reload(): void {
    this.updates.requestReload();
  }
}
