import { ChangeDetectionStrategy, Component, OnInit, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { HttpClient } from '@angular/common/http';
import { ActivatedRoute } from '@angular/router';

import { API_BASE } from '../../core/config';
import { ApiError } from '../../core/models';

/** The screen a reset link opens: a new password, typed twice. */
@Component({
  selector: 'app-reset-page',
  imports: [FormsModule],
  templateUrl: './reset-page.html',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class ResetPage implements OnInit {
  private readonly http = inject(HttpClient);
  private readonly route = inject(ActivatedRoute);

  protected readonly password = signal('');
  protected readonly again = signal('');
  protected readonly message = signal('');
  protected readonly failure = signal('');
  protected readonly done = signal(false);
  protected readonly busy = signal(false);
  private token = '';

  ngOnInit(): void {
    this.token = this.route.snapshot.queryParamMap.get('token') ?? '';
    if (!this.token) {
      this.failure.set('اللينك ناقص. اطلب لينك جديد من صفحة نسيت كلمة المرور.');
    }
  }

  protected submit(): void {
    if (this.password() !== this.again()) {
      this.failure.set('كلمتين السر مش زي بعض.');
      return;
    }

    this.busy.set(true);
    this.failure.set('');
    this.http.post(`${API_BASE}/auth/reset`, { token: this.token, password: this.password() }).subscribe({
      next: () => {
        this.busy.set(false);
        this.done.set(true);
        this.message.set('كلمة السر اتغيرت. تقدر تدخل بيها دلوقتي.');
      },
      error: (error: { error?: ApiError }) => {
        this.busy.set(false);
        this.failure.set(error?.error?.error ?? 'اللينك مش صالح. اطلب لينك جديد.');
      },
    });
  }
}
