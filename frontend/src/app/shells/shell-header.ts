import { ChangeDetectionStrategy, Component, inject, input } from '@angular/core';

import { Auth } from '../core/auth';
import { ThemeService } from '../core/theme';

/**
 * The chrome every shell shares: the v7 lockup, the user chip, the theme toggle and sign-out. Navigation is not here: each
 * shell owns its own, so a trader's sidebar and an admin's cannot end up as one list with everything appended.
 *
 * It is a component rather than three copies so the three shells cannot drift in what they offer.
 */
@Component({
  selector: 'app-shell-header',
  templateUrl: './shell-header.html',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class ShellHeader {
  protected readonly auth = inject(Auth);
  protected readonly theme = inject(ThemeService);
  /** What the bar says about who is signed in, or null where nobody is. */
  readonly chip = input<string | null>(null);

  /** Whether sign-out belongs in this shell. */
  readonly signedIn = input(false);

  /** The line beside the lockup, when the shell wants one. */
  readonly tag = input<string | null>('ملف المنتجات من قناة أو متجر');

  /**
   * The bar's lockup for the current theme. Two files rather than one with a media query, because the theme toggle sets
   * data-theme on the document and a CSS media query cannot see that.
   */
  protected lockup(): string {
    return this.theme.isDark()
      ? 'sanfbox-topbar-lockup-dark@2x.png'
      : 'sanfbox-topbar-lockup-light@2x.png';
  }
}
