import { ChangeDetectionStrategy, Component, OnInit, computed, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';

import { DirectoryApi, DirectoryAudit, DirectoryEntry, DirectorySource, SourceStatus, Visibility } from '../../core/directory';
import { dateOnly, stamp } from '../../core/format';
import { LanguageService } from '../../core/language';
import { ApiError } from '../../core/models';
import { TableWrap } from '../../core/table-wrap';
import { DialogComponent } from '../../shared/dialog';

/**
 * The directory screen: every supplier, how visible it is, and every source it has with its state. Hiding a supplier
 * or denying a source here is the same control a build obeys - the API checks it before any build starts - so this
 * screen is where the rule is set, not a display of it.
 */
@Component({
  selector: 'app-directory-page',
  imports: [DialogComponent, FormsModule, TableWrap],
  templateUrl: './directory-page.html',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class DirectoryPage implements OnInit {
  private readonly api = inject(DirectoryApi);

  /** The screen's words and digits come from the interface language, so one switch turns the whole page. */
  protected readonly language = inject(LanguageService);

  protected readonly rows = signal<DirectoryEntry[]>([]);
  protected readonly note = signal('');
  protected readonly error = signal('');

  protected readonly visibleOnly = signal(false);

  protected readonly asking = signal<DirectoryEntry | null>(null);
  protected readonly askingSource = signal<DirectorySource | null>(null);
  protected readonly nextStatus = signal<SourceStatus>('Denied');
  protected readonly nextVisibility = signal<Visibility>('Hidden');
  protected readonly reason = signal('');

  /** The last day the authorization holds, in parts: the native date field prints its own month-first form in Arabic, so the
   * screen asks for the date in the product's own words instead. All three empty means no end date. */
  protected readonly expiryYear = signal('');
  protected readonly expiryMonth = signal('');
  protected readonly expiryDay = signal('');

  /** The years the control offers: this one and the five after it. */
  protected readonly expiryYears = Array.from({ length: 6 }, (_, index) => new Date().getFullYear() + index);

  /**
   * The month names the control offers, in order, with the number a date needs. They come from the interface's language rather
   * than from a list written here, so an English screen offers English months without a second list to keep in step.
   */
  protected readonly expiryMonths = computed(() => {
    const locale = this.language.language() === 'en' ? 'en-GB' : 'ar-EG';
    return Array.from({ length: 12 }, (_, month) => new Intl.DateTimeFormat(locale, { month: 'long' }).format(new Date(2026, month, 1)));
  });

  /** True when the move being asked for brings a revoked source back, which is a new authorization rather than an edit. */
  protected readonly reauthorising = signal(false);

  protected readonly trailFor = signal<DirectoryEntry | null>(null);
  protected readonly trail = signal<DirectoryAudit[]>([]);

  ngOnInit(): void {
    this.load();
  }

  protected load(): void {
    this.api.list(this.visibleOnly()).subscribe({
      next: (rows) => this.rows.set(rows),
      error: (error: { error?: ApiError }) => this.error.set(error?.error?.error ?? this.language.t('directory.readFailed')),
    });
  }

  protected toggleVisibleOnly(): void {
    this.visibleOnly.set(!this.visibleOnly());
    this.load();
  }

  protected askVisibility(row: DirectoryEntry, visibility: Visibility): void {
    this.asking.set(row);
    this.askingSource.set(null);
    this.nextVisibility.set(visibility);
    this.reason.set('');
    this.note.set('');
    this.error.set('');
  }

  protected askSource(row: DirectoryEntry, source: DirectorySource, status: SourceStatus, reauthorising = false): void {
    this.asking.set(row);
    this.askingSource.set(source);
    this.nextStatus.set(status);
    this.reauthorising.set(reauthorising);

    // An end date already set is shown as it stands, so renewing a source is editing the part that changes.
    const set = source.expiresAt ? source.expiresAt.slice(0, 10).split('-') : null;
    this.expiryYear.set(set ? String(Number(set[0])) : '');
    this.expiryMonth.set(set ? String(Number(set[1])) : '');
    this.expiryDay.set(set ? String(Number(set[2])) : '');
    this.reason.set('');
    this.note.set('');
    this.error.set('');
  }

  protected close(): void {
    this.asking.set(null);
    this.askingSource.set(null);
    this.reauthorising.set(false);
  }

  protected confirm(): void {
    const row = this.asking();
    if (!row) {
      return;
    }

    const source = this.askingSource();
    const done = () => {
      this.close();
      this.load();
    };
    const failed = (error: { error?: ApiError }) => this.error.set(error?.error?.error ?? this.language.t('directory.changeFailed'));

    if (source) {
      // The last day the permission holds: the chosen day runs to its end, so the moment it ends is 23:59:59 that day.
      const parts = [this.expiryYear(), this.expiryMonth(), this.expiryDay()].map(part => part.trim());
      const given = parts.filter(part => part.length > 0).length;
      if (given > 0 && given < 3) {
        this.error.set(this.language.t('directory.expiryParts'));
        return;
      }

      const expiresAt = given === 3
        ? new Date(Number(parts[0]), Number(parts[1]) - 1, Number(parts[2]), 23, 59, 59).toISOString()
        : null;

      this.api
        .setSourceStatus(row.id, {
          identityKey: source.identityKey,
          status: this.nextStatus(),
          reason: this.reason(),
          expiresAt,
          reauthorising: this.reauthorising(),
        })
        .subscribe({
          next: () => {
            this.note.set(this.language.t(this.reauthorising() ? 'directory.noteReauthorised' : 'directory.noteSourceChanged'));
            done();
          },
          error: failed,
        });
      return;
    }

    this.api.setVisibility(row.id, { visibility: this.nextVisibility(), reason: this.reason() }).subscribe({
      next: () => {
        this.note.set(this.language.t(this.nextVisibility() === 'Visible' ? 'directory.noteShown' : 'directory.noteHidden'));
        done();
      },
      error: failed,
    });
  }

  protected openTrail(row: DirectoryEntry): void {
    this.trailFor.set(row);
    this.trail.set([]);
    this.api.audit(row.id).subscribe({
      next: (rows) => this.trail.set(rows),
      error: (error: { error?: ApiError }) => this.error.set(error?.error?.error ?? this.language.t('directory.trailFailed')),
    });
  }

  protected closeTrail(): void {
    this.trailFor.set(null);
  }

  /** The state in the operator's words, from the catalogue, so the screen and the audit trail say the same thing in both languages. */
  protected statusLabel(status: SourceStatus): string {
    switch (status) {
      case 'Qualified':
        return this.language.t('directory.statusQualified');
      case 'Denied':
        return this.language.t('directory.statusDenied');
      case 'Paused':
        return this.language.t('directory.statusPaused');
      case 'Expired':
        return this.language.t('directory.statusExpired');
      case 'Revoked':
        return this.language.t('directory.statusRevoked');
      default:
        return this.language.t('directory.statusProposed');
    }
  }

  /** The date the control currently spells out, in the product's own form, so the operator sees what it means. */
  protected chosenExpiryLabel(): string {
    const year = this.expiryYear();
    const month = this.expiryMonth();
    const day = this.expiryDay();
    if (!year || !month || !day) {
      return '';
    }

    const picked = new Date(Number(year), Number(month) - 1, Number(day), 23, 59, 59);
    return dateOnly(picked.toISOString()) + ' ' + this.language.number(Number(year));
  }

  /** The end date as a person reads it, in the product's own date form, or nothing when the source has none. */
  protected expiryLabel(expiresAt: string | null): string {
    return expiresAt ? this.language.t('directory.until', { date: stamp(expiresAt) }) : '';
  }

  protected kindLabel(kind: string): string {
    return this.language.t(kind === 'Website' ? 'directory.kindWebsite' : kind === 'Manual' ? 'directory.kindManual' : kind === 'DirectFile' ? 'directory.kindFile' : 'directory.kindChannel');
  }

  /** The trail's action in the operator's words; the action itself is an identifier the store writes. */
  protected actionLabel(action: string): string {
    switch (action) {
      case 'source-added':
        return this.language.t('directory.actionAdded');
      case 'source-qualified':
        return this.language.t('directory.actionQualified');
      case 'source-denied':
        return this.language.t('directory.actionDenied');
      case 'source-paused':
        return this.language.t('directory.actionPaused');
      case 'source-expired':
        return this.language.t('directory.actionExpired');
      case 'source-revoked':
        return this.language.t('directory.actionRevoked');
      case 'source-reauthorised':
        return this.language.t('directory.actionReauthorised');
      case 'supplier-shown':
        return this.language.t('directory.actionShown');
      case 'supplier-hidden':
        return this.language.t('directory.actionHidden');
      default:
        return action;
    }
  }

  protected when(value: string): string {
    const at = new Date(value);
    return Number.isNaN(at.getTime()) ? value : at.toLocaleString('ar-EG', { dateStyle: 'short', timeStyle: 'short' });
  }
}
