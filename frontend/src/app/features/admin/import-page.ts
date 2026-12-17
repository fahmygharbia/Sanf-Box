import { ChangeDetectionStrategy, Component, OnInit, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';

import { arabicDigits, stamp } from '../../core/format';
import { ImportsApi, ImportOutcome, ImportRun } from '../../core/imports';
import { ApiError } from '../../core/models';
import { Supplier, SuppliersApi } from '../../core/suppliers';
import { TableWrap } from '../../core/table-wrap';

/**
 * The import screen: a file the operator already has, read first and stored only when they say so.
 *
 * Nothing is written by looking. A preview maps the file and shows every row and every fault, and the commit is a second
 * press that names what it will write. The server owns the caps and the rules; this page shows what it answered rather
 * than deciding any of it, because a screen that quietly dropped a bad row would hide the reason the operator needs.
 */
@Component({
  selector: 'app-import-page',
  imports: [FormsModule, TableWrap],
  templateUrl: './import-page.html',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class ImportPage implements OnInit {
  private readonly imports = inject(ImportsApi);
  private readonly suppliersApi = inject(SuppliersApi);

  protected readonly stamp = stamp;
  protected readonly arabicDigits = arabicDigits;

  protected readonly suppliers = signal<Supplier[]>([]);
  protected readonly supplierId = signal('');
  protected readonly file = signal<File | null>(null);
  protected readonly previewing = signal(false);
  protected readonly committing = signal(false);
  protected readonly outcome = signal<ImportOutcome | null>(null);
  protected readonly error = signal('');
  protected readonly notice = signal('');
  protected readonly runs = signal<ImportRun[]>([]);

  ngOnInit(): void {
    this.loadSuppliers();
    this.loadRuns();
  }

  protected loadSuppliers(): void {
    this.suppliersApi.list('telegram', '').subscribe({
      next: (channels) => this.suppliersApi.list('website', '').subscribe({
        next: (sites) => {
          this.suppliers.set([...channels, ...sites]);
          if (!this.supplierId() && this.suppliers().length > 0) {
            this.supplierId.set(this.suppliers()[0].id);
          }
        },
        error: (failure: { error?: ApiError }) => this.error.set(failure?.error?.error ?? 'مقدرتش أقرأ الموردين.'),
      }),
      error: (failure: { error?: ApiError }) => this.error.set(failure?.error?.error ?? 'مقدرتش أقرأ الموردين.'),
    });
  }

  protected loadRuns(): void {
    this.imports.list().subscribe({
      next: (runs) => this.runs.set(runs),
      // The list is a convenience; a failure to read it must not hide the form that does the work.
      error: () => this.runs.set([]),
    });
  }

  protected chooseFile(event: Event): void {
    const input = event.target as HTMLInputElement;
    this.file.set(input.files && input.files.length > 0 ? input.files[0] : null);
    this.outcome.set(null);
    this.notice.set('');
    this.error.set('');
  }

  /** Reads and maps the file without storing anything. The answer carries every fault, so nothing is discovered later. */
  protected preview(): void {
    const file = this.file();
    if (!file || !this.supplierId()) {
      this.error.set('اختار المورد والملف الأول.');
      return;
    }

    this.previewing.set(true);
    this.error.set('');
    this.notice.set('');
    this.outcome.set(null);

    this.imports.preview(this.supplierId(), file).subscribe({
      next: (outcome) => {
        this.outcome.set(outcome);
        this.previewing.set(false);
      },
      error: (failure: { error?: ApiError }) => {
        this.error.set(failure?.error?.error ?? 'مقدرتش أقرا الملف.');
        this.previewing.set(false);
      },
    });
  }

  /** Writes what the preview showed. The sentence says how many rows it will write before it runs. */
  protected commit(): void {
    const outcome = this.outcome();
    if (!outcome?.id) {
      return;
    }

    this.committing.set(true);
    this.error.set('');
    this.notice.set('');

    this.imports.commit(outcome.id).subscribe({
      next: (committed) => {
        this.outcome.set(committed);
        this.notice.set(`اتحفظ ${this.arabicDigits(committed.committed)} صف.`);
        this.committing.set(false);
        this.loadRuns();
      },
      error: (failure: { error?: ApiError }) => {
        this.error.set(failure?.error?.error ?? 'مقدرتش أحفظ الاستيراد.');
        this.committing.set(false);
      },
    });
  }

  /** What the commit button says it will do, in the operator's words rather than a count on its own. */
  protected commitSentence(): string {
    const outcome = this.outcome();
    if (!outcome) {
      return '';
    }

    const rows = this.arabicDigits(outcome.rows - outcome.rowFaults.length);
    return outcome.rowFaults.length > 0
      ? `هيتحفظ ${rows} صف، و${this.arabicDigits(outcome.rowFaults.length)} صف فيه مشكلة ومش هيتحفظ.`
      : `هيتحفظ ${rows} صف.`;
  }

  protected fieldLabel(field: string): string {
    switch (field) {
      case 'Title':
        return 'الاسم';
      case 'Sku':
        return 'الكود';
      case 'Category':
        return 'التصنيف';
      case 'UnitPrice':
        return 'سعر الوحدة';
      case 'CartonPrice':
        return 'سعر الكرتونة';
      case 'Currency':
        return 'العملة';
      case 'Unit':
        return 'الوحدة';
      case 'UnitsPerCarton':
        return 'الكرتونة كام';
      case 'MinimumOrder':
        return 'أقل طلب';
      default:
        return field;
    }
  }

  protected stateLabel(state: string | null): string {
    switch (state) {
      case 'Previewed':
        return 'اتقرا ولسه متحفظش';
      case 'Committed':
        return 'اتحفظ';
      default:
        return state ?? '—';
    }
  }
}
