import { ChangeDetectionStrategy, Component, OnInit, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';

import { EmailApi, EmailKind, EmailProvider } from '../../core/email';
import { stamp } from '../../core/format';
import { LanguageService } from '../../core/language';
import { ApiError } from '../../core/models';

/**
 * The system email, as frames 21 and 21b draw it: the fields sit in their own panel, the save row stays
 * outside it, and the way it sends decides which fields exist - a server, a port, a user and a password
 * for SMTP, or one token and the from address for a provider like Brevo. The secret is only ever shown
 * masked, replaced from a field on its own line, and the card ends with the last email that left.
 */
@Component({
  selector: 'app-email-page',
  imports: [FormsModule],
  templateUrl: './email-page.html',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class EmailPage implements OnInit {
  private readonly api = inject(EmailApi);

  /** The screen's words come from the interface language, so one switch turns the whole page. */
  protected readonly language = inject(LanguageService);

  protected readonly stamp = stamp;
  protected readonly current = signal<EmailProvider | null>(null);
  protected readonly lastSent = signal<{ recipient: string; subject: string; sentAt: string } | null>(null);
  protected readonly kind = signal<EmailKind>('smtp');
  protected readonly name = signal('');
  protected readonly host = signal('');
  protected readonly port = signal<number | null>(587);
  protected readonly userName = signal('');
  protected readonly fromAddress = signal('');
  protected readonly kindOpen = signal(false);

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
        this.name.set(active.name || this.language.t('email.defaultName'));
        this.host.set(active.host ?? '');
        this.port.set(active.port);
        this.userName.set(active.userName ?? '');
        this.fromAddress.set(active.fromAddress);
      },
      error: (error: { error?: ApiError }) => this.error.set(this.serverError(error?.error?.error, 'email.readFailed')),
    });

    this.api.lastSent().subscribe({
      next: (last) => this.lastSent.set(last),
      error: () => this.lastSent.set(null),
    });
  }

  /** A refusal the server sent: its own words in Arabic, the screen's own sentence in English. */
  private serverError(error: string | undefined, fallbackKey: string): string {
    return this.language.isArabic() && error ? error : this.language.t(fallbackKey);
  }

  protected pickKind(kind: EmailKind): void {
    this.kind.set(kind);
    this.kindOpen.set(false);
  }

  /** The settings alone. A secret typed but not confirmed here is not sent. */
  protected save(): void {
    this.send(null, this.language.t('email.saved'));
  }

  /** The button beside the secret field: it replaces the secret with what was pasted next to it. */
  protected replaceSecret(): void {
    const secret = this.secretDraft().trim();
    if (!secret) {
      this.error.set(this.language.t(this.kind() === 'smtp' ? 'email.pastePasswordFirst' : 'email.pasteTokenFirst'));
      return;
    }

    this.send(secret, this.language.t(this.kind() === 'smtp' ? 'email.passwordReplaced' : 'email.tokenReplaced'));
  }

  private send(secret: string | null, done: string): void {
    this.error.set('');
    this.note.set('');
    this.api
      .save({
        kind: this.kind(),
        name: this.name(),
        host: this.kind() === 'smtp' ? this.host() : null,
        port: this.kind() === 'smtp' ? Number(this.port()) : null,
        userName: this.kind() === 'smtp' ? this.userName() : null,
        secret,
        fromAddress: this.fromAddress(),
        isActive: true,
      })
      .subscribe({
        next: (saved) => {
          this.secretDraft.set('');
          this.note.set(done);
          this.current.update((row) => (row ? { ...row, name: saved.name, maskedTail: saved.maskedTail, isActive: saved.isActive } : row));
        },
        error: (error: { error?: ApiError }) => this.error.set(this.serverError(error?.error?.error, 'email.saveFailed')),
      });
  }

  protected mask(tail: string | null): string {
    return tail ? '…' + tail : '';
  }
}
