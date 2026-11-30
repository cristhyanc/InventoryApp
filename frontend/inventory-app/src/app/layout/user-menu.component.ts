import { Component, ElementRef, EventEmitter, HostListener, Input, Output, ViewChild } from '@angular/core';
import { PRIVACY_POLICY_ROUTE, TERMS_OF_USE_ROUTE } from '../public/legal/legal-routes';

/**
 * The signed-in user control in the top-right of the application header (issue #391).
 *
 * It is presentation only: the shell keeps the MSAL identity and the redirect calls, and this
 * component shows the active account and reports the two intents the application actually has.
 * There is deliberately no profile or account destination here, because no such page exists.
 *
 * The one thing it links rather than reports is the published Terms of Use and Privacy Policy
 * (issue #1259): signed-in pages have to offer both, and this menu is the one control on every one
 * of them. Both links are static destinations, so they need no access answer and nothing is
 * projected for them.
 *
 * An entry that needs an access answer is **projected** into the panel rather than built here, so
 * that stays true: `RolePreviewMenuComponent`'s **View as** section (issue #721) decides for itself
 * whether it is offered, and closes this panel through {@link close} when it acts.
 */
@Component({
  selector: 'app-user-menu',
  standalone: true,
  template: `
    @if (isSignedIn) {
      <div class="relative">
        <button
          #trigger
          type="button"
          class="flex max-w-56 items-center gap-2 rounded-full border border-md-gray-300 bg-white py-1 pl-1 pr-3 text-md-body text-md-gray-800 transition hover:bg-md-gray-100"
          aria-haspopup="true"
          [attr.aria-expanded]="isOpen"
          [attr.aria-controls]="isOpen ? panelId : null"
          [attr.aria-label]="displayName + ' account menu'"
          (click)="toggle()"
        >
          @if (initials) {
            <span
              aria-hidden="true"
              class="flex h-7 w-7 shrink-0 items-center justify-center rounded-full bg-md-dark text-xs font-semibold text-white"
              >{{ initials }}</span
            >
          }
          <span class="truncate">{{ displayName }}</span>
          <span aria-hidden="true" class="text-xs text-md-gray-500">&#9662;</span>
        </button>

        @if (isOpen) {
          <div
            [id]="panelId"
            role="group"
            aria-label="Account"
            class="absolute right-0 z-40 mt-2 w-60 rounded-md-card border border-md-gray-200 bg-white p-2 text-md-body shadow-md"
          >
            <p class="px-3 py-2 text-md-gray-500">
              Signed in as
              <span class="block truncate font-medium text-md-gray-800">{{ displayName }}</span>
            </p>
            <!--
              Whatever the shell composes into the menu, which today is the Super Admin's
              **View as** entry (issue #721). It is projected rather than built here so this
              component keeps owning no access decision of its own.
            -->
            <ng-content />
            <div class="my-1 border-t border-md-gray-200"></div>
            <!--
              The published Terms of Use and Privacy Policy (issue #1259). Signed-in pages have to
              link both, and this menu is on every one of them. Both open in a new tab, so reading
              them never costs whatever the person was in the middle of, and both are ordinary
              href links rather than router links because a new tab is a fresh document load anyway.
            -->
            <a
              [href]="termsOfUseUrl"
              target="_blank"
              rel="noopener"
              class="block rounded-md-control px-3 py-2 text-md-gray-800 no-underline transition hover:bg-md-gray-100"
              data-testid="user-menu-terms-of-use"
              >Terms of Use</a
            >
            <a
              [href]="privacyPolicyUrl"
              target="_blank"
              rel="noopener"
              class="block rounded-md-control px-3 py-2 text-md-gray-800 no-underline transition hover:bg-md-gray-100"
              data-testid="user-menu-privacy-policy"
              >Privacy Policy</a
            >
            <div class="my-1 border-t border-md-gray-200"></div>
            <button
              type="button"
              class="w-full rounded-md-control px-3 py-2 text-left text-md-gray-800 transition hover:bg-md-gray-100"
              (click)="requestSignOut()"
            >
              Sign out
            </button>
          </div>
        }
      </div>
    } @else {
      <button type="button" class="btn btn-primary btn-sm" (click)="signInRequested.emit()">Sign in</button>
    }
  `
})
export class UserMenuComponent {
  @Input({ required: true }) isSignedIn = false;

  /** The MSAL account's display name or username; empty when neither is available. */
  @Input() userName = '';

  @Output() readonly signInRequested = new EventEmitter<void>();
  @Output() readonly signOutRequested = new EventEmitter<void>();

  readonly panelId = 'user-menu-panel';

  readonly termsOfUseUrl = `/${TERMS_OF_USE_ROUTE}`;
  readonly privacyPolicyUrl = `/${PRIVACY_POLICY_ROUTE}`;

  isOpen = false;

  @ViewChild('trigger') private readonly trigger?: ElementRef<HTMLButtonElement>;

  constructor(private readonly elementRef: ElementRef<HTMLElement>) {}

  get displayName(): string {
    return this.userName.trim() || 'Signed-in user';
  }

  get initials(): string {
    return this.userName
      .trim()
      .split(/\s+/)
      .filter((part) => part.length > 0)
      .slice(0, 2)
      .map((part) => part[0].toUpperCase())
      .join('');
  }

  toggle(): void {
    this.isOpen = !this.isOpen;
  }

  /**
   * Closes the panel, for projected content that has just acted on the operator's behalf: a click
   * inside the menu is a click inside this element, so nothing else would dismiss it.
   */
  close(): void {
    this.isOpen = false;
  }

  requestSignOut(): void {
    this.isOpen = false;
    this.signOutRequested.emit();
  }

  /**
   * A click outside the menu closes it - except one inside an open modal dialog, such as the install
   * help the menu's **Install Restockroo** entry opens (issue #1387): the page behind a modal is
   * inert, so that click was never on the page, and closing the panel would take away the entry that
   * focus returns to when the dialog closes.
   */
  @HostListener('document:click', ['$event'])
  onDocumentClick(event: MouseEvent): void {
    const target = event.target as Node;
    if (this.isOpen && !this.elementRef.nativeElement.contains(target) && !isInsideOpenDialog(target)) {
      this.isOpen = false;
    }
  }

  /** An Escape a modal dialog over the menu already handled is that dialog's, not the menu's (issue #1387). */
  @HostListener('document:keydown.escape', ['$event'])
  onEscape(event?: Event): void {
    if (this.isOpen && !event?.defaultPrevented) {
      this.isOpen = false;
      this.trigger?.nativeElement.focus();
    }
  }
}

function isInsideOpenDialog(target: Node | null): boolean {
  return target instanceof Element && target.closest('dialog[open]') !== null;
}
