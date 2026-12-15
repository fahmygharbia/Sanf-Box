import { ChangeDetectionStrategy, Component, OnInit, computed, inject, signal } from '@angular/core';
import { NavigationEnd, Router, RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';
import { filter } from 'rxjs';

import { Auth } from './core/auth';
import { ThemeService } from './core/theme';

interface NavLink {
  path: string;
  label: string;
  exact: boolean;
}

@Component({
  selector: 'app-root',
  imports: [RouterOutlet, RouterLink, RouterLinkActive],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <header class="bar">
      <div class="brand">
        <span class="name">Sanf Box</span>
        <span class="mark">SB</span>
        <span class="tag">باك المورد من قناة أو متجر</span>
      </div>
      <nav class="bar-actions">
        @for (link of links(); track link.path) {
          <a class="ghost" [routerLink]="link.path" routerLinkActive="active" [routerLinkActiveOptions]="{ exact: link.exact }">
            {{ link.label }}
          </a>
        }
        <button type="button" class="ghost" (click)="theme.toggle()">
          {{ theme.isDark() ? 'الوضع الفاتح' : 'الوضع الغامق' }}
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
   * The bar shows the section you are in and the ones that belong with it, which is how frames 02, 03,
   * 05, 21, 25 and 27 draw it: الباك، المفاتيح، الصلاحيات for the keys screens, الإيميل only while you
   * are in the email settings, الموردين only on the suppliers screens. One entry per place, never two.
   */
  protected readonly links = computed<NavLink[]>(() => {
    const path = this.url();
    const admin = this.auth.isAdmin();
    const suppliers = path.startsWith('/suppliers');
    const email = path.startsWith('/admin/email');
    const links: NavLink[] = [{ path: '/', label: 'الباك', exact: true }];

    if (admin) {
      links.push({ path: '/admin', label: 'المفاتيح', exact: true });
    }

    if (admin && !suppliers) {
      links.push({ path: '/admin/access', label: 'الصلاحيات', exact: false });
    }

    if (admin && (email || suppliers)) {
      links.push({ path: '/admin/email', label: 'الإيميل', exact: false });
    }

    if (suppliers) {
      links.push({ path: '/suppliers', label: 'الموردين', exact: false });
    }

    return links;
  });

  ngOnInit(): void {
    this.auth.load();
    this.router.events.pipe(filter((event) => event instanceof NavigationEnd)).subscribe((event) => {
      this.url.set((event as NavigationEnd).urlAfterRedirects);
    });
  }
}
