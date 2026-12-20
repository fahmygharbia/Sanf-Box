import { ChangeDetectionStrategy, Component, inject, input, signal } from '@angular/core';
import { NavigationEnd, Router, RouterLink } from '@angular/router';
import { filter } from 'rxjs';

import { LanguageService } from '../core/language';
import { NavGroup, NavLink, activePath } from './shell-links';

/**
 * A shell's own navigation: the reference's sidebar, which becomes a horizontal strip on a phone.
 *
 * Each shell passes its own groups, so the trader's list and the admin's cannot be one list. A group with no screens in it is
 * not drawn at all, which is how the console stays honest about how much of it is built.
 */
@Component({
  selector: 'app-shell-sidebar',
  imports: [RouterLink],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <aside class="aside" [attr.aria-label]="label() || null">
      @for (group of groups(); track group.labelKey) {
        @if (group.labelKey) {
          <h3>{{ language.t(group.labelKey) }}</h3>
        }
        @for (link of group.links; track link.path) {
          <a [routerLink]="link.path" [class.active]="isActive(link)">
            <svg class="nav-glyph" viewBox="0 0 24 24" aria-hidden="true">
              @switch (link.glyph) {
                @case ('extract') {
                  <path d="M4 7h16v13H4z" />
                  <path d="M4 7l3-3h10l3 3" />
                  <path d="M9 12h6" />
                }
                @case ('results') {
                  <path d="M11 4a7 7 0 1 0 0 14 7 7 0 0 0 0-14z" />
                  <path d="M16.5 16.5L21 21" />
                }
                @case ('suppliers') {
                  <path d="M3 9l9-5 9 5v10a1 1 0 0 1-1 1H4a1 1 0 0 1-1-1z" />
                  <path d="M9 20v-6h6v6" />
                }
                @case ('keys') {
                  <circle cx="8" cy="12" r="3.2" />
                  <path d="M11.2 12H21" />
                  <path d="M17 12v3" />
                  <path d="M20 12v2.5" />
                }
                @case ('access') {
                  <circle cx="9" cy="8.5" r="3.2" />
                  <path d="M3.5 20c0-3.3 2.5-5.5 5.5-5.5s5.5 2.2 5.5 5.5" />
                  <path d="M17 8v6" />
                  <path d="M14.5 11.5h5" />
                }
                @case ('jobs') {
                  <path d="M4 6h16M4 12h10M4 18h7" />
                  <circle cx="18" cy="17" r="3" />
                }
                @case ('cache') {
                  <path d="M4 7c0-1.7 3.6-3 8-3s8 1.3 8 3-3.6 3-8 3-8-1.3-8-3z" />
                  <path d="M4 7v10c0 1.7 3.6 3 8 3s8-1.3 8-3V7" />
                  <path d="M4 12c0 1.7 3.6 3 8 3s8-1.3 8-3" />
                }
                @case ('quality') {
                  <path d="M4 6h10l6 6v6a1 1 0 0 1-1 1H4a1 1 0 0 1-1-1V7a1 1 0 0 1 1-1z" />
                  <path d="M8.5 12.5l2.2 2.2 4.3-4.6" />
                }
                @case ('email') {
                  <rect x="3" y="6" width="18" height="12" rx="2" />
                  <path d="M3.5 7.5l8.5 6 8.5-6" />
                }
              }
            </svg>
            <span>{{ language.t(link.labelKey) }}</span>
          </a>
        }
      }
    </aside>
  `,
})
export class ShellSidebar {
  protected readonly language = inject(LanguageService);

  private readonly router = inject(Router);

  readonly groups = input<NavGroup[]>([]);

  /**
   * What the strip is called for a screen reader: the workspace's own name, not a generic "navigation". The shell supplies it
   * from the catalogue, because a default written here would be in one language and would outlive the switch.
   */
  readonly label = input('');

  private readonly url = signal(this.router.url);

  constructor() {
    this.router.events.pipe(filter((event) => event instanceof NavigationEnd)).subscribe((event) => {
      this.url.set((event as NavigationEnd).urlAfterRedirects);
    });
  }

  protected isActive(link: NavLink): boolean {
    return activePath(this.groups().flatMap((group) => group.links), this.url()) === link.path;
  }
}
