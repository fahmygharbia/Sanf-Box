import { ChangeDetectionStrategy, Component, inject, input } from '@angular/core';

import { Auth } from '../core/auth';
import { LanguageService } from '../core/language';
import { ThemeService } from '../core/theme';

/**
 * The chrome every shell shares: the v7 mark, the user chip, the theme toggle and sign-out. Navigation is not here: each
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
  protected readonly language = inject(LanguageService);
  protected readonly theme = inject(ThemeService);
  /** What the bar says about who is signed in, or null where nobody is. */
  readonly chip = input<string | null>(null);

  /** Whether sign-out belongs in this shell. */
  readonly signedIn = input(false);

  /**
   * The bar lockup for the current theme: the light and dark files are separate drawings, so the app's own theme decides
   * which one, not the operating system's colour scheme.
   */
  protected lockup(): string {
    // Root-absolute, not relative: a relative source resolves against the current route, so the wordmark loaded at "/" and 404ed on every
    // screen with a path - which is most of them, including every admin page.
    return this.theme.isDark() ? '/sanfbox-lockup-bar-28-dark.svg' : '/sanfbox-lockup-bar-28.svg';
  }

  /** The line beside the mark, when the shell wants one. */
  readonly tag = input<string | null>(null);
}
