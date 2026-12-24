import { Component, DestroyRef, OnDestroy, OnInit, inject } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { Meta } from '@angular/platform-browser';
import { ActivatedRoute } from '@angular/router';
import { Subscription, filter, take } from 'rxjs';
import { BrandLogoComponent } from '../../components/shared/brand-logo.component';
import { ConnectionStatusService } from '../../pwa/connection-status.service';
import { OfflineBannerComponent } from '../../pwa/offline-banner.component';
import { FeedbackFormComponent } from './feedback-form.component';
import { FEEDBACK_TOKEN_PARAM } from './feedback-routes';
import {
  FEEDBACK_LOADING_MESSAGE,
  FEEDBACK_LOOKUP_ERROR_MESSAGE,
  FEEDBACK_LOOKUP_OFFLINE_MESSAGE,
  FEEDBACK_UNAVAILABLE_HINT,
  FEEDBACK_UNAVAILABLE_MESSAGE
} from './feedback-messages';
import { FeedbackLookupOutcome, PublicFeedbackService } from './public-feedback.service';

export type FeedbackPageState = 'loading' | 'ready' | 'unavailable' | 'error' | 'offline';

/**
 * The public page a customer reaches by scanning a machine's sticker (issue #1412).
 *
 * It is a routed page in the public layout with no guard at all, so it opens - and refreshes - the
 * same for a signed-out visitor and a signed-in member, and never sends anybody to sign-in,
 * onboarding or the dashboard. It owns the link lookup and its states; the draft and everything about
 * sending it belong to `FeedbackFormComponent`, composed in once the lookup found the link.
 *
 * **The token goes nowhere but the two API calls.** It is read from the address bar and sent in the
 * lookup's and the submission's JSON bodies. While the page is shown the document's referrer policy
 * is `no-referrer` (as `staticwebapp.config.json` also sends for `/feedback/*`), so no request this
 * page makes - the two API calls included - and no link it offers names the page's address; the
 * Privacy Policy link opens in a new tab with `rel="noreferrer"` as well.
 */
@Component({
  selector: 'app-feedback-page',
  standalone: true,
  imports: [BrandLogoComponent, OfflineBannerComponent, FeedbackFormComponent],
  templateUrl: './feedback-page.component.html'
})
export class FeedbackPageComponent implements OnInit, OnDestroy {
  readonly loadingMessage = FEEDBACK_LOADING_MESSAGE;
  readonly unavailableMessage = FEEDBACK_UNAVAILABLE_MESSAGE;
  readonly unavailableHint = FEEDBACK_UNAVAILABLE_HINT;
  readonly errorMessage = FEEDBACK_LOOKUP_ERROR_MESSAGE;
  readonly offlineMessage = FEEDBACK_LOOKUP_OFFLINE_MESSAGE;

  state: FeedbackPageState = 'loading';
  token = '';
  publicLabel = '';

  private lookup: Subscription | null = null;
  private waitForConnection: Subscription | null = null;
  private previousReferrerPolicy: string | null = null;

  private readonly route = inject(ActivatedRoute);
  private readonly feedback = inject(PublicFeedbackService);
  private readonly connection = inject(ConnectionStatusService);
  private readonly meta = inject(Meta);
  private readonly destroyRef = inject(DestroyRef);

  ngOnInit(): void {
    this.previousReferrerPolicy = this.meta.getTag('name="referrer"')?.content ?? null;
    this.meta.updateTag({ name: 'referrer', content: 'no-referrer' });

    this.route.paramMap.pipe(takeUntilDestroyed(this.destroyRef)).subscribe((params) => {
      this.token = (params.get(FEEDBACK_TOKEN_PARAM) ?? '').trim();
      this.load();
    });
  }

  ngOnDestroy(): void {
    this.lookup?.unsubscribe();
    this.waitForConnection?.unsubscribe();
    if (this.previousReferrerPolicy === null) {
      this.meta.removeTag('name="referrer"');
    } else {
      this.meta.updateTag({ name: 'referrer', content: this.previousReferrerPolicy });
    }
  }

  retry(): void {
    this.load();
  }

  /** The form says the link stopped working after it loaded (a `404` on send). */
  onUnavailable(): void {
    this.state = 'unavailable';
  }

  private load(): void {
    this.lookup?.unsubscribe();
    this.waitForConnection?.unsubscribe();
    this.publicLabel = '';

    if (this.token.length === 0) {
      this.state = 'unavailable';
      return;
    }

    if (!this.connection.isOnline) {
      this.showOffline();
      return;
    }

    this.state = 'loading';
    this.lookup = this.feedback.lookup(this.token).subscribe((outcome) => this.onLookup(outcome));
  }

  private onLookup(outcome: FeedbackLookupOutcome): void {
    this.lookup = null;
    switch (outcome.kind) {
      case 'found':
        this.publicLabel = outcome.publicLabel;
        this.state = 'ready';
        return;
      case 'unavailable':
        this.state = 'unavailable';
        return;
      case 'network':
        if (!this.connection.isOnline) {
          this.showOffline();
          return;
        }
        this.state = 'error';
        return;
      default:
        this.state = 'error';
    }
  }

  /** Offline before the form loaded: say so, and load it by itself once the device is back online. */
  private showOffline(): void {
    this.state = 'offline';
    this.waitForConnection = this.connection.online$
      .pipe(
        filter((online) => online),
        take(1)
      )
      .subscribe(() => this.load());
  }
}
