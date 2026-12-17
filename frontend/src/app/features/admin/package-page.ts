import { ChangeDetectionStrategy, Component, OnInit, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';

import { arabicDigits, breakableSource, money, stamp } from '../../core/format';
import { ApiError } from '../../core/models';
import { ResultPage, ResultRow, ResultsApi } from '../../core/results';
import { Supplier, SuppliersApi } from '../../core/suppliers';
import { TableWrap } from '../../core/table-wrap';

/**
 * The package before it is built: exactly the rows it would carry, read through the same query the results screen uses, so a
 * preview cannot disagree with what a build would write.
 *
 * It answers the three questions an operator has before spending a build: what is in it, is anything missing from it, and how
 * many rows. The cap is the screen's own - a preview that quietly stopped at a page would read as the whole package.
 */
@Component({
  selector: 'app-package-page',
  imports: [FormsModule, TableWrap],
  templateUrl: './package-page.html',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class PackagePage implements OnInit {
  private readonly results = inject(ResultsApi);
  private readonly suppliersApi = inject(SuppliersApi);

  protected readonly arabicDigits = arabicDigits;
  protected readonly money = money;
  protected readonly stamp = stamp;
  protected readonly breakableSource = breakableSource;

  protected readonly suppliers = signal<Supplier[]>([]);
  protected readonly supplierId = signal('');
  protected readonly page = signal<ResultPage | null>(null);
  protected readonly loading = signal(false);
  protected readonly error = signal('');

  ngOnInit(): void {
    this.suppliersApi.list('telegram', '').subscribe({
      next: (channels) => this.suppliersApi.list('website', '').subscribe({
        next: (sites) => {
          this.suppliers.set([...channels, ...sites]);
          this.preview();
        },
        error: (failure: { error?: ApiError }) => this.error.set(failure?.error?.error ?? 'مقدرتش أقرا الموردين.'),
      }),
      error: (failure: { error?: ApiError }) => this.error.set(failure?.error?.error ?? 'مقدرتش أقرا الموردين.'),
    });
  }

  /**
   * What is missing from a row, in words. A row of dashes tells an operator nothing: it could be a row the package cannot carry
   * or one whose reading simply did not publish a value, and those are different answers. A row without a price cannot be
   * carried at all, so it is marked rather than quietly printed with a dash where the number belongs.
   */
  protected rowProblems(row: ResultRow): string[] {
    const problems: string[] = [];
    if (row.price === null) {
      problems.push('السعر ناقص');
    }
    if (!row.unit) {
      problems.push('الوحدة ناقصة');
    }
    if (!row.source) {
      problems.push('المصدر مش مسجل');
    }
    if (!row.readAt) {
      problems.push('مفيش تاريخ قراءة');
    }
    return problems;
  }

  /** A row the package cannot carry, marked so it cannot be read as an ordinary row. */
  protected blocked(row: ResultRow): boolean {
    return row.price === null;
  }

  protected preview(): void {
    this.loading.set(true);
    this.error.set('');
    this.results.search({ supplier: this.supplierId() || undefined, name: undefined }).subscribe({
      next: (page) => {
        this.page.set(page);
        this.loading.set(false);
      },
      error: (failure: { error?: ApiError }) => {
        this.error.set(failure?.error?.error ?? 'مقدرتش أجهز المعاينة.');
        this.loading.set(false);
      },
    });
  }
}
