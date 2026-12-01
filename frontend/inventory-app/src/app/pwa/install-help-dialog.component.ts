import { Component } from '@angular/core';
import { ModalDialogComponent } from '../components/shared/modal-dialog/modal-dialog.component';
import { InstallPromptService } from './install-prompt.service';

/**
 * The help **Install Restockroo** shows when the browser has no install prompt to offer
 * (issue #1387): the iPhone/iPad Safari steps, or short help for any other browser. The shell
 * renders it once, outside both the landing page and the signed-in chrome, so it is the same
 * dialog wherever the entry was chosen and it stays open even after the menu that opened it closes.
 */
@Component({
  selector: 'app-install-help-dialog',
  standalone: true,
  imports: [ModalDialogComponent],
  template: `
    @if (install.helpKind; as kind) {
      <app-modal-dialog dialogTitle="Install Restockroo" testId="install-help-dialog" (closeRequested)="close()">
        @if (kind === 'ios') {
          <p class="mb-3">Add Restockroo to your Home Screen from Safari:</p>
          <ol class="list-decimal space-y-2 pl-5" data-testid="install-help-ios">
            <li>Tap <strong>Share</strong> (the square with an arrow pointing up) in Safari's toolbar.</li>
            <li>Scroll down and tap <strong>Add to Home Screen</strong>.</li>
            <li>If <strong>Open as Web App</strong> is offered, keep it turned on, then tap <strong>Add</strong>.</li>
            <li>Open Restockroo from its icon on your Home Screen.</li>
          </ol>
        } @else {
          <div data-testid="install-help-browser">
            <p class="mb-3">This browser hasn't offered to install Restockroo here. You can still install it from the browser:</p>
            <ul class="list-disc space-y-2 pl-5">
              <li><strong>Computer (Chrome or Edge)</strong>: use the install icon in the address bar, or the browser menu's install option.</li>
              <li><strong>Android (Chrome)</strong>: open the menu (&#8942;), then <strong>Install app</strong> or <strong>Add to Home screen</strong>.</li>
              <li><strong>iPhone or iPad</strong>: open this page in Safari, then tap <strong>Share</strong> and <strong>Add to Home Screen</strong>.</li>
            </ul>
            @if (install.wasPromptDismissed) {
              <p class="mt-3 value-muted" data-testid="install-help-dismissed-note">
                You closed the install prompt earlier. The browser may offer it again later, or you can install from its menu.
              </p>
            }
          </div>
        }
        <button dialog-actions type="button" class="btn btn-primary" data-dialog-autofocus (click)="close()">Done</button>
      </app-modal-dialog>
    }
  `
})
export class InstallHelpDialogComponent {
  constructor(readonly install: InstallPromptService) {}

  close(): void {
    this.install.closeHelp();
  }
}
