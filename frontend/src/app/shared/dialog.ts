import { ChangeDetectionStrategy, Component, input, output } from '@angular/core';

/**
 * The frame every modal on these screens shares: a backdrop that closes on a click, and a card that
 * does not. The card's own contents are projected, so a screen keeps its markup and its handlers and
 * the frame is written once. `display: contents` keeps the host out of the layout, so the backdrop is
 * positioned by the same global rule as before.
 */
@Component({
  selector: 'sb-dialog',
  template: `
    <div class="modal-backdrop" (click)="dismiss.emit()">
      <div
        class="modal card"
        [class]="cardClass()"
        (click)="$event.stopPropagation()"
        [attr.role]="role()"
        [attr.aria-label]="ariaLabel()"
      >
        <ng-content />
      </div>
    </div>
  `,
  styles: `
    :host {
      display: contents;
    }
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class DialogComponent {
  /** Extra classes for the card, such as the picture viewer's wider frame. */
  readonly cardClass = input('');
  readonly role = input<string | null>(null);
  readonly ariaLabel = input<string | null>(null);
  /** A click on the backdrop. The card stops its own clicks, so this fires only outside it. */
  readonly dismiss = output<void>();
}
