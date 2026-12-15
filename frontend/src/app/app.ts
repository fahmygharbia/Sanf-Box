import { ChangeDetectionStrategy, Component, OnInit, inject } from '@angular/core';
import { RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';

import { Auth } from './core/auth';
import { ThemeService } from './core/theme';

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
        @if (auth.signedIn()) {
          <a class="ghost" routerLink="/" routerLinkActive="active" [routerLinkActiveOptions]="{ exact: true }">الباك</a>
          @if (auth.isAdmin()) {
            <a class="ghost" routerLink="/admin" routerLinkActive="active">المفاتيح</a>
            <a class="ghost" routerLink="/admin/access" routerLinkActive="active">الصلاحيات</a>
          }
          <button type="button" class="ghost" (click)="auth.signOut()">خروج</button>
        }
        <button type="button" class="ghost" (click)="theme.toggle()">
          {{ theme.isDark() ? 'الوضع الفاتح' : 'الوضع الغامق' }}
        </button>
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

  ngOnInit(): void {
    this.auth.load();
  }
}
