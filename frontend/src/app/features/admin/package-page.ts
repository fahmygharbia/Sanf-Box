import { ChangeDetectionStrategy, Component, OnInit, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';

import { breakableSource, money, stamp } from '../../core/format';
import { LanguageService } from '../../core/language';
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

  /** The screen's words and digits come from the interface language, so one switch turns the whole page. */
  protected readonly language = inject(LanguageService);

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
        error: (failure: { error?: ApiError }) => this.error.set(this.serverError(failure?.error?.error, 'package.suppliersUnreadable')),
      }),
      error: (failure: { error?: ApiError }) => this.error.set(this.serverError(failure?.error?.error, 'package.suppliersUnreadable')),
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
      problems.push(this.language.t('package.problemPrice'));
    }
    if (!row.unit) {
      problems.push(this.language.t('package.problemUnit'));
    }
    if (!row.source) {
      problems.push(this.language.t('package.problemSource'));
    }
    if (!row.readAt) {
      problems.push(this.language.t('package.problemReadAt'));
    }
    return problems;
  }

  /** A row the package cannot carry, marked so it cannot be read as an ordinary row. */
  protected blocked(row: ResultRow): boolean {
    return row.price === null;
  }

  /** A refusal the server sent: its own words in Arabic, the screen's own sentence in English. */
  private serverError(error: string | undefined, fallbackKey: string): string {
    return this.language.isArabic() && error ? error : this.language.t(fallbackKey);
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
        this.error.set(this.serverError(failure?.error?.error, 'package.previewFailed'));
        this.loading.set(false);
      },
    });
  }
}
