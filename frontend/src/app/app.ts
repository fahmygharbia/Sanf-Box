import { ChangeDetectionStrategy, Component, OnInit, computed, inject, signal } from '@angular/core';
import { NavigationEnd, Router, RouterLink, RouterOutlet } from '@angular/router';
import { filter } from 'rxjs';

import { Auth } from './core/auth';
import { ThemeService } from './core/theme';

interface NavLink {
  path: string;
  label: string;
  /** The glyph the frames put before the label. */
  glyph: 'extract' | 'suppliers' | 'keys' | 'access' | 'email' | 'jobs' | 'cache';
  /** Every route this item stands for, so a sub-screen never leaves the bar with nothing active. */
  matches: string[];
}

@Component({
  selector: 'app-root',
  imports: [RouterOutlet, RouterLink],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @if (showHeader()) {
    <header class="bar">
      <div class="brand">
        <!-- The lockup carries the mark and the wordmark, at its own 2x size (176x44 -> 88x22). The theme decides which
             file, because the app's toggle sets data-theme and no media query can follow it. -->
        <img
          class="lockup"
          [src]="lockup()"
          width="88"
          height="22"
          alt="Sanf Box" />
        <span class="tag">ملف المنتجات من قناة أو متجر</span>
      </div>
      <nav class="bar-actions">
        @for (link of links(); track link.path) {
          <a class="ghost" [routerLink]="link.path" [class.active]="isActive(link)">
            <svg class="nav-glyph" viewBox="0 0 24 24" aria-hidden="true">
              @switch (link.glyph) {
                @case ('extract') {
                  <path d="M4 7h16v13H4z" />
                  <path d="M4 7l3-3h10l3 3" />
                  <path d="M9 12h6" />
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
                @case ('email') {
                  <rect x="3" y="6" width="18" height="12" rx="2" />
                  <path d="M3.5 7.5l8.5 6 8.5-6" />
                }
              }
            </svg>
            <span>{{ link.label }}</span>
          </a>
        }
        <button
          type="button"
          class="ghost theme-toggle"
          (click)="theme.toggle()"
          [attr.aria-label]="theme.isDark() ? 'الوضع الفاتح' : 'الوضع الغامق'"
          [attr.title]="theme.isDark() ? 'الوضع الفاتح' : 'الوضع الغامق'"
        >
          @if (theme.isDark()) {
            <svg class="theme-glyph" viewBox="0 0 24 24" aria-hidden="true">
              <circle cx="12" cy="12" r="4" />
              <path d="M12 3v2M12 19v2M3 12h2M19 12h2M5.6 5.6l1.4 1.4M17 17l1.4 1.4M18.4 5.6L17 7M7 17l-1.4 1.4" />
            </svg>
          } @else {
            <svg class="theme-glyph" viewBox="0 0 24 24" aria-hidden="true">
              <path d="M20 14.5A8 8 0 0 1 9.5 4a8.5 8.5 0 1 0 10.5 10.5z" />
            </svg>
          }
        </button>
        @if (auth.signedIn()) {
          <span class="divider" aria-hidden="true"></span>
          <button type="button" class="ghost signout" (click)="auth.signOut()">
            <svg class="glyph" viewBox="0 0 24 24" aria-hidden="true">
              <path d="M13 4h5a2 2 0 0 1 2 2v12a2 2 0 0 1-2 2h-5" />
              <path d="M9 8l-4 4 4 4" />
              <path d="M5 12h9" />
            </svg>
            <span>خروج</span>
          </button>
        }
      </nav>
    </header>
    }

    <main>
      <router-outlet />
    </main>
  `,
})
export class App implements OnInit {
  protected readonly theme = inject(ThemeService);
  protected readonly auth = inject(Auth);
  private readonly router = inject(Router);
  private readonly url = signal(this.router.url);

  /**
   * The bar's lockup for the current theme. Two files rather than one with a media query, because the theme toggle sets
   * data-theme on the document and a CSS media query cannot see that: the lockup has to follow the person's choice in the
   * app, not their operating system.
   */
  protected lockup(): string {
    return this.theme.isDark()
      ? 'sanfbox-topbar-lockup-dark@2x.png'
      : 'sanfbox-topbar-lockup-light@2x.png';
  }

  /**
   * One bar on every screen, whatever the route: an allowed account sees what it may use, an admin sees
   * the admin screens beside it. Only the active item differs from one route to the next.
   */
  protected readonly links = computed<NavLink[]>(() => {
    const links: NavLink[] = [
      { path: '/', label: 'استخراج المنتجات', glyph: 'extract', matches: ['/'] },
      { path: '/suppliers', label: 'الموردين', glyph: 'suppliers', matches: ['/suppliers', '/admin/suppliers'] },
    ];

    if (this.auth.isAdmin()) {
      links.push({ path: '/admin', label: 'المفاتيح', glyph: 'keys', matches: ['/admin'] });
      links.push({ path: '/admin/directory', label: 'الدليل', glyph: 'suppliers', matches: ['/admin/directory'] });
      links.push({ path: '/admin/access', label: 'الصلاحيات', glyph: 'access', matches: ['/admin/access'] });
      links.push({ path: '/admin/email', label: 'الإيميل', glyph: 'email', matches: ['/admin/email'] });
      links.push({ path: '/admin/jobs', label: 'المهام', glyph: 'jobs', matches: ['/admin/jobs'] });
      links.push({ path: '/admin/cache', label: 'الكاش', glyph: 'cache', matches: ['/admin/cache'] });
    }

    return links;
  });

  /**
   * Exactly one item is active. The longest match wins, so /admin/access lights الصلاحيات and not the
   * المفاتيح item whose group also starts with /admin.
   */
  /**
   * The header belongs to the signed-in product. The sign-in, forgot and reset screens are one card and
   * nothing else, which is how frame 04 draws them: no nav, no theme toggle, no sign-out.
   */
  protected readonly showHeader = computed(() => {
    const url = this.url().split('?')[0];
    return !['/login', '/forgot', '/reset'].some((path) => url === path || url.startsWith(path + '/'));
  });

  protected isActive(link: NavLink): boolean {
    const url = this.url().split('?')[0];
    const matching = this.links().filter((candidate) =>
      candidate.matches.some((match) => (match === '/' ? url === '/' : url === match || url.startsWith(match + '/'))),
    );

    const longest = matching.reduce<NavLink | null>(
      (best, candidate) => (best === null || this.longestMatch(candidate) > this.longestMatch(best) ? candidate : best),
      null,
    );

    return longest?.path === link.path;
  }

  private longestMatch(link: NavLink): number {
    return Math.max(...link.matches.map((match) => match.length));
  }

  ngOnInit(): void {
    this.auth.load();
    this.router.events.pipe(filter((event) => event instanceof NavigationEnd)).subscribe((event) => {
      this.url.set((event as NavigationEnd).urlAfterRedirects);
    });
  }
}
