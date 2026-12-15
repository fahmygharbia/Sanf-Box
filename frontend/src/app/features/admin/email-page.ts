import { ChangeDetectionStrategy, Component, OnInit, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';

import { EmailApi, EmailKind, EmailProvider } from '../../core/email';
import { ApiError } from '../../core/models';

/**
 * The system email, as frames 21 and 21b draw it: the way it sends is a dropdown, and the fields below
 * follow it - a server, a port, a user and a password for SMTP, or one token and the from address for a
 * provider like Brevo. The secret is only ever shown masked, and replacing it is a modal.
 */
@Component({
  selector: 'app-email-page',
  imports: [FormsModule],
  templateUrl: './email-page.html',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class EmailPage implements OnInit {
  private readonly api = inject(EmailApi);

  protected readonly current = signal<EmailProvider | null>(null);
  protected readonly kind = signal<EmailKind>('smtp');
  protected readonly name = signal('الإيميل الأساسي');
  protected readonly host = signal('');
  protected readonly port = signal<number | null>(587);
  protected readonly userName = signal('');
  protected readonly fromAddress = signal('');
  protected readonly kindOpen = signal(false);

  protected readonly secretOpen = signal(false);
  protected readonly secretDraft = signal('');

  protected readonly note = signal('');
  protected readonly error = signal('');

  ngOnInit(): void {
    this.api.providers().subscribe({
      next: (rows) => {
        const active = rows.find((row) => row.isActive) ?? rows[0] ?? null;
        if (!active) {
          return;
        }

        this.current.set(active);
        this.kind.set(active.kind);
        this.name.set(active.name);
        this.host.set(active.host ?? '');
        this.port.set(active.port);
        this.userName.set(active.userName ?? '');
        this.fromAddress.set(active.fromAddress);
      },
      error: (error: { error?: ApiError }) => this.error.set(error?.error?.error ?? 'مقدرتش أقرأ إعدادات الإيميل.'),
    });
  }

  protected pickKind(kind: EmailKind): void {
    this.kind.set(kind);
    this.kindOpen.set(false);
  }

  protected openSecret(): void {
    this.secretDraft.set('');
    this.secretOpen.set(true);
  }

  protected cancelSecret(): void {
    this.secretOpen.set(false);
  }

  protected save(): void {
    this.error.set('');
    this.note.set('');
    this.api
      .save({
        kind: this.kind(),
        name: this.name(),
        host: this.kind() === 'smtp' ? this.host() : null,
        port: this.kind() === 'smtp' ? this.port() : null,
        userName: this.kind() === 'smtp' ? this.userName() : null,
        secret: this.secretDraft().trim() ? this.secretDraft().trim() : null,
        fromAddress: this.fromAddress(),
        isActive: true,
      })
      .subscribe({
        next: (saved) => {
          this.secretOpen.set(false);
          this.secretDraft.set('');
          this.note.set('الإعدادات اتحفظت. التغيير بيسري على الروابط اللي هتتبعت بعد كده.');
          this.current.update((row) => (row ? { ...row, name: saved.name, maskedTail: saved.maskedTail, isActive: saved.isActive } : row));
        },
        error: (error: { error?: ApiError }) => this.error.set(error?.error?.error ?? 'الإعدادات ماتحفظتش.'),
      });
  }

  protected mask(tail: string | null): string {
    return tail ? '…' + tail : '';
  }
}
