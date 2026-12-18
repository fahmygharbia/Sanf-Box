import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { Router } from '@angular/router';

import { Auth } from '../../core/auth';
import { ThemeService } from '../../core/theme';
import { ApiError } from '../../core/models';

/** The sign-in screen: one card, the brand above it, and the same answer for every refusal. */
@Component({
  selector: 'app-login-page',
  imports: [FormsModule],
  templateUrl: './login-page.html',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class LoginPage {
  private readonly auth = inject(Auth);
  private readonly theme = inject(ThemeService);
  private readonly router = inject(Router);

  protected readonly email = signal('');
  protected readonly password = signal('');
  protected readonly message = signal('');
  protected readonly busy = signal(false);

  /** The bar lockup for the current theme, root-absolute for the same reason the bar's is. */
  protected lockup(): string {
    return this.theme.isDark() ? '/sanfbox-lockup-bar-28-dark.svg' : '/sanfbox-lockup-bar-28.svg';
  }

  protected submit(): void {
    const email = this.email().trim();
    const password = this.password();
    if (!email || !password) {
      this.message.set('اكتب الإيميل وكلمة المرور.');
      return;
    }

    this.busy.set(true);
    this.message.set('');
    this.auth.signIn(email, password).subscribe({
      next: () => {
        this.busy.set(false);
        void this.router.navigateByUrl('/');
      },
      error: (error: { error?: ApiError; status?: number }) => {
        this.busy.set(false);
        this.message.set(error?.error?.error ?? 'الإيميل أو الباسورد مش صح.');
      },
    });
  }
}
