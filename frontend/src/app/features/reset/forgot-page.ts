import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { HttpClient } from '@angular/common/http';

import { API_BASE } from '../../core/config';
import { ApiError } from '../../core/models';

/**
 * "نسيت كلمة المرور": an email in, a link out. The answer never says whether the email is on the list;
 * a missing sender is said plainly, because that is about the tool and not about the person asking.
 */
@Component({
  selector: 'app-forgot-page',
  imports: [FormsModule],
  templateUrl: './forgot-page.html',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class ForgotPage {
  private readonly http = inject(HttpClient);

  protected readonly email = signal('');
  protected readonly message = signal('');
  protected readonly failure = signal('');
  protected readonly busy = signal(false);

  protected submit(): void {
    const email = this.email().trim();
    if (!email) {
      this.failure.set('اكتب الإيميل الأول.');
      return;
    }

    this.busy.set(true);
    this.failure.set('');
    this.message.set('');

    this.http.post<{ sent: boolean; error?: string }>(`${API_BASE}/auth/forgot`, { email }).subscribe({
      next: (answer) => {
        this.busy.set(false);
        if (answer.sent) {
          this.message.set('لو الإيميل ده مسموح، اللينك اتبعت عليه. اللينك صالح لمدة ساعتين.');
        } else {
          this.failure.set(answer.error ?? 'الإيميل ماتبعتش.');
        }
      },
      error: (error: { error?: ApiError }) => {
        this.busy.set(false);
        this.failure.set(error?.error?.error ?? 'حصلت مشكلة، جرب تاني.');
      },
    });
  }
}
