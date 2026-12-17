import { ChangeDetectionStrategy, Component, inject, input, signal } from '@angular/core';
import { NavigationEnd, Router, RouterLink } from '@angular/router';
import { filter } from 'rxjs';

import { Auth } from '../core/auth';
import { ThemeService } from '../core/theme';
import { NavLink, activePath } from './shell-links';

/**
 * The chrome every shell shares: the v7 lockup, its own navigation, the user chip, the theme toggle and sign-out.
 *
 * It is a component rather than three copies so the three shells cannot drift apart in what they offer, and it is not the
 * root app's header: each shell passes its own links, and a trader's shell never receives an admin's.
 */
@Component({
  selector: 'app-shell-header',
  imports: [RouterLink],
  templateUrl: './shell-header.html',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class ShellHeader {
  protected readonly auth = inject(Auth);
  protected readonly theme = inject(ThemeService);
  private readonly router = inject(Router);

  /** This shell's destinations. Empty for the public shell, which has none yet. */
  readonly links = input<NavLink[]>([]);

  /** What the bar says about who is signed in, or null where nobody is. */
  readonly chip = input<string | null>(null);

  /** Whether sign-out belongs in this shell. */
  readonly signedIn = input(false);

  /** The line beside the lockup, when the shell wants one. */
  readonly tag = input<string | null>('ملف المنتجات من قناة أو متجر');

  private readonly url = signal(this.router.url);

  constructor() {
    this.router.events.pipe(filter((event) => event instanceof NavigationEnd)).subscribe((event) => {
      this.url.set((event as NavigationEnd).urlAfterRedirects);
    });
  }

  /**
   * The bar's lockup for the current theme. Two files rather than one with a media query, because the theme toggle sets
   * data-theme on the document and a CSS media query cannot see that.
   */
  protected lockup(): string {
    return this.theme.isDark()
      ? 'sanfbox-topbar-lockup-dark@2x.png'
      : 'sanfbox-topbar-lockup-light@2x.png';
  }

  protected isActive(link: NavLink): boolean {
    return activePath(this.links(), this.url()) === link.path;
  }
}
