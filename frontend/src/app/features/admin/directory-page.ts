import { ChangeDetectionStrategy, Component, OnInit, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';

import { DirectoryApi, DirectoryAudit, DirectoryEntry, DirectorySource, SourceStatus, Visibility } from '../../core/directory';
import { ApiError } from '../../core/models';
import { TableWrap } from '../../core/table-wrap';

/**
 * The directory screen: every supplier, how visible it is, and every source it has with its state. Hiding a supplier
 * or denying a source here is the same control a build obeys - the API checks it before any build starts - so this
 * screen is where the rule is set, not a display of it.
 */
@Component({
  selector: 'app-directory-page',
  imports: [FormsModule, TableWrap],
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

  protected askSource(row: DirectoryEntry, source: DirectorySource, status: SourceStatus): void {
    this.asking.set(row);
    this.askingSource.set(source);
    this.nextStatus.set(status);
    this.reason.set('');
    this.note.set('');
    this.error.set('');
  }

  protected close(): void {
    this.asking.set(null);
    this.askingSource.set(null);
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
      this.api.setSourceStatus(row.id, { identityKey: source.identityKey, status: this.nextStatus(), reason: this.reason() }).subscribe({
        next: () => {
          this.note.set('حالة المصدر اتغيرت.');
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
      default:
        return 'مقترح';
    }
  }

  /**
   * The site's own name rather than the tail of its address. This column exists to tell an operator which site a supplier
   * came from, and an ellipsis at the end of a long link hid exactly that - "...ple-supplier.example" says nothing. The
   * whole address stays on the tag's title for the times the path matters.
   */
  protected sourceLabel(value: string): string {
    const trimmed = (value ?? '').trim();
    if (!trimmed) {
      return '—';
    }

    const withoutScheme = trimmed.replace(/^https?:\/\//i, '');
    const host = withoutScheme.split(/[/?#]/)[0];
    return host || trimmed;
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
