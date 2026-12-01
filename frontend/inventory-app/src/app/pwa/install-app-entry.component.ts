import { Component, Input } from '@angular/core';
import { InstallPromptService } from './install-prompt.service';

/**
 * Where the **Install Restockroo** entry sits (issue #1387, decision D3):
 * - `menu`: an item in the signed-in user menu, styled like that menu's other items;
 * - `landing-bar`: a button in the landing page header on a wide layout;
 * - `landing-menu`: a full-width button in the landing page header's narrow-layout menu.
 */
export type InstallEntryPlacement = 'menu' | 'landing-bar' | 'landing-menu';

/**
 * The **Install Restockroo** entry (issue #1387). Every placement uses the same
 * {@link InstallPromptService}, so the landing page and the user menu offer exactly the same
 * action and both disappear once Restockroo runs installed. It is an ordinary button: it is only
 * ever acted on when the person chooses it, never shown as an automatic prompt.
 */
@Component({
  selector: 'app-install-app-entry',
  standalone: true,
  template: `
    @if (install.isEntryAvailable) {
      @switch (placement) {
        @case ('menu') {
          <div class="my-1 border-t border-md-gray-200"></div>
          <button
            type="button"
            class="w-full rounded-md-control px-3 py-2 text-left text-md-gray-800 transition hover:bg-md-gray-100"
            data-testid="install-entry-menu"
            (click)="choose()"
          >
            Install Restockroo
          </button>
        }
        @case ('landing-bar') {
          <button type="button" class="rr-button-ghost hidden lg:inline-flex" data-testid="install-entry-landing" (click)="choose()">
            Install Restockroo
          </button>
        }
        @case ('landing-menu') {
          <button type="button" class="rr-button-secondary w-full" data-testid="install-entry-landing-menu" (click)="choose()">
            Install Restockroo
          </button>
        }
      }
    }
  `
})
export class InstallAppEntryComponent {
  @Input({ required: true }) placement!: InstallEntryPlacement;

  constructor(readonly install: InstallPromptService) {}

  choose(): void {
    void this.install.requestInstall();
  }
}
