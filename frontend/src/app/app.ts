import { ChangeDetectionStrategy, Component, OnInit, computed, inject } from '@angular/core';
import { RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';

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
        <span class="tag">ملف المنتجات من قناة أو متجر</span>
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
  /**
   * One bar on every screen, whatever the route: an allowed account sees what it may use, an admin sees
   * the admin screens beside it. Only the active item differs from one route to the next.
   */
  protected readonly links = computed<NavLink[]>(() => {
    const links: NavLink[] = [
      { path: '/', label: 'استخراج المنتجات', exact: true },
      { path: '/suppliers', label: 'الموردين', exact: false },
    ];

    if (this.auth.isAdmin()) {
      links.push({ path: '/admin', label: 'المفاتيح', exact: true });
      links.push({ path: '/admin/access', label: 'الصلاحيات', exact: false });
      links.push({ path: '/admin/email', label: 'الإيميل', exact: false });
    }

    return links;
  });

  ngOnInit(): void {
    this.auth.load();
  }
}
