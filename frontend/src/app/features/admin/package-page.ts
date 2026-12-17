import { ChangeDetectionStrategy, Component, OnInit, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';

import { arabicDigits, stamp } from '../../core/format';
import { ApiError } from '../../core/models';
import { ResultPage, ResultsApi } from '../../core/results';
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
  protected readonly stamp = stamp;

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
