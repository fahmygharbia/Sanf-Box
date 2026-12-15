import { ChangeDetectionStrategy, Component, OnInit, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { HttpClient } from '@angular/common/http';

import { API_BASE } from '../../core/config';
import { arabicDigits, dateOnly, latinDigits, stamp } from '../../core/format';
import { AccountRow, ApiError } from '../../core/models';

/**
 * The access screen: who may sign in, what they may do, and how many tries they have left. A form is
 * never inline above the table - adding an email is a button and a modal.
 */
@Component({
  selector: 'app-access-page',
  imports: [FormsModule],
  templateUrl: './access-page.html',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class AccessPage implements OnInit {
  private readonly http = inject(HttpClient);

  protected readonly stamp = stamp;
  protected readonly dateOnly = dateOnly;
  protected readonly arabicDigits = arabicDigits;
  protected readonly rows = signal<AccountRow[]>([]);
  protected readonly note = signal('');
  protected readonly error = signal('');
  protected readonly modalOpen = signal(false);
  protected readonly draftEmail = signal('');
  protected readonly draftRole = signal<'User' | 'Admin'>('User');
  protected readonly draftAllowance = signal(30);

  ngOnInit(): void {
    this.load();
  }

  protected load(): void {
    this.http.get<AccountRow[]>(`${API_BASE}/accounts`).subscribe({
      next: (rows) => this.rows.set(rows),
      error: (error: { error?: ApiError }) => this.error.set(error?.error?.error ?? 'مقدرتش أقرأ الحسابات.'),
    });
  }

  protected openModal(): void {
    this.draftEmail.set('');
    this.draftRole.set('User');
    this.draftAllowance.set(30);
    this.note.set('');
    this.error.set('');
    this.modalOpen.set(true);
  }

  protected closeModal(): void {
    this.modalOpen.set(false);
  }

  protected add(): void {
    const email = this.draftEmail().trim();
    if (!email) {
      this.error.set('اكتب الإيميل.');
      return;
    }

    this.http
      .post(`${API_BASE}/accounts`, { email, role: this.draftRole(), allowance: this.draftAllowance() })
      .subscribe({
        next: () => {
          this.modalOpen.set(false);
          this.note.set('الإيميل اتضاف. أول دخول ليه هيحدد كلمة السر.');
          this.load();
        },
        error: (error: { error?: ApiError }) => this.error.set(error?.error?.error ?? 'الإيميل ماتضافش.'),
      });
  }

  protected setAllowance(row: AccountRow, allowance: number): void {
    this.http.put(`${API_BASE}/accounts/${row.id}/allowance`, { allowance }).subscribe({
      next: () => this.load(),
      error: (error: { error?: ApiError }) => this.error.set(error?.error?.error ?? 'الحد ماتحفظش.'),
    });
  }

  protected resetPassword(row: AccountRow): void {
    this.http.post(`${API_BASE}/accounts/${row.id}/reset-password`, {}).subscribe({
      next: () => {
        this.note.set('الباسورد اتشال. أول دخول جديد هيحدد واحد.');
        this.load();
      },
      error: (error: { error?: ApiError }) => this.error.set(error?.error?.error ?? 'مقدرتش أشيل الباسورد.'),
    });
  }

  /** Stopping an account keeps its row and its counter; only the door closes. */
  protected revoke(row: AccountRow): void {
    this.http.post(`${API_BASE}/accounts/${row.id}/revoke`, {}).subscribe({
      next: () => {
        this.note.set('الصلاحية اتشالت.');
        this.load();
      },
      error: (error: { error?: ApiError }) => this.error.set(error?.error?.error ?? 'الصلاحية ماتشالتش.'),
    });
  }

  protected reallow(row: AccountRow): void {
    this.http.post(`${API_BASE}/accounts/${row.id}/reallow`, {}).subscribe({
      next: () => this.load(),
      error: (error: { error?: ApiError }) => this.error.set(error?.error?.error ?? 'الصلاحية ماترجعتش.'),
    });
  }

  protected onAllowanceInput(row: AccountRow, value: string): void {
    // The box is read in Arabic digits, so what is typed comes back as Arabic-Indic.
    const allowance = Number(latinDigits(value));
    if (Number.isFinite(allowance) && allowance >= 0) {
      this.setAllowance(row, allowance);
    }
  }
}
