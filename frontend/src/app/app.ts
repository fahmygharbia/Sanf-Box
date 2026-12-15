import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { RouterLink, RouterOutlet } from '@angular/router';

import { ThemeService } from './core/theme';

@Component({
  selector: 'app-root',
  imports: [RouterOutlet, RouterLink],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <header class="bar">
      <div class="brand">
        <span class="mark">SB</span>
        <span class="name">Sanf Box</span>
        <span class="tag">باك المورد من قناة أو متجر</span>
      </div>
      <nav class="bar-actions">
        <a class="ghost" routerLink="/admin">الأدمن</a>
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
export class App {
  protected readonly theme = inject(ThemeService);
}
