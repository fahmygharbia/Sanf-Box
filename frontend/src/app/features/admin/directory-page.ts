import { ChangeDetectionStrategy, Component, OnInit, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';

import { DirectoryApi, DirectoryAudit, DirectoryEntry, DirectorySource, SourceStatus, Visibility } from '../../core/directory';
import { stamp } from '../../core/format';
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

  protected readonly rows = signal<DirectoryEntry[]>([]);
  protected readonly note = signal('');
  protected readonly error = signal('');

  protected readonly visibleOnly = signal(false);

  protected readonly asking = signal<DirectoryEntry | null>(null);
  protected readonly askingSource = signal<DirectorySource | null>(null);
  protected readonly nextStatus = signal<SourceStatus>('Denied');
  protected readonly nextVisibility = signal<Visibility>('Hidden');
  protected readonly reason = signal('');

  /** The last day the authorization holds, as the date input gives it, or empty for a source with no end date. */
  protected readonly nextExpiry = signal('');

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
      error: (error: { error?: ApiError }) => this.error.set(error?.error?.error ?? 'مقدرتش أقرأ الدليل.'),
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

    // An end date already set is shown as it stands, so renewing a source is editing one field rather than retyping it.
    this.nextExpiry.set(source.expiresAt ? source.expiresAt.slice(0, 10) : '');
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
    const failed = (error: { error?: ApiError }) => this.error.set(error?.error?.error ?? 'التغيير متمش.');

    if (source) {
      // The date the operator picked is the last day the permission holds, so the moment it ends is the end of that day.
      const picked = this.nextExpiry().trim();
      const expiresAt = picked ? new Date(picked + 'T23:59:59').toISOString() : null;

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
            this.note.set(this.reauthorising() ? 'المصدر رجع بصلاحية جديدة، والسجل فيه إنها إعادة تصريح.' : 'حالة المصدر اتغيرت.');
            done();
          },
          error: failed,
        });
      return;
    }

    this.api.setVisibility(row.id, { visibility: this.nextVisibility(), reason: this.reason() }).subscribe({
      next: () => {
        this.note.set(this.nextVisibility() === 'Visible' ? 'المورد بقى ظاهر.' : 'المورد اتقفل، ومش هينفع نبني منه.');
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
      error: (error: { error?: ApiError }) => this.error.set(error?.error?.error ?? 'مقدرتش أقرأ السجل.'),
    });
  }

  protected closeTrail(): void {
    this.trailFor.set(null);
  }

  protected statusLabel(status: SourceStatus): string {
    switch (status) {
      case 'Qualified':
        return 'مقبول';
      case 'Denied':
        return 'مرفوض';
      case 'Paused':
        return 'موقوف';
      case 'Expired':
        return 'صلاحيته خلصت';
      case 'Revoked':
        return 'اتسحب';
      default:
        return 'مقترح';
    }
  }

  /** The end date as a person reads it, in the product's own date form, or nothing when the source has none. */
  protected expiryLabel(expiresAt: string | null): string {
    return expiresAt ? 'لحد ' + stamp(expiresAt) : '';
  }

  protected kindLabel(kind: string): string {
    return kind === 'Website' ? 'موقع' : kind === 'Manual' ? 'إدخال يدوي' : kind === 'DirectFile' ? 'ملف' : 'قناة تلجرام';
  }

  protected actionLabel(action: string): string {
    switch (action) {
      case 'source-added':
        return 'مصدر اتضاف';
      case 'source-qualified':
        return 'مصدر اتقبل';
      case 'source-denied':
        return 'مصدر اترفض';
      case 'source-paused':
        return 'مصدر اتوقف';
      case 'source-expired':
        return 'صلاحية المصدر خلصت';
      case 'source-revoked':
        return 'مصدر اتسحب';
      case 'source-reauthorised':
        return 'مصدر رجع بصلاحية جديدة';
      case 'supplier-shown':
        return 'المورد بقى ظاهر';
      case 'supplier-hidden':
        return 'المورد اتقفل';
      default:
        return action;
    }
  }

  protected when(value: string): string {
    const at = new Date(value);
    return Number.isNaN(at.getTime()) ? value : at.toLocaleString('ar-EG', { dateStyle: 'short', timeStyle: 'short' });
  }
}
