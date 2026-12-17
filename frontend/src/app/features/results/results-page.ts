import { ChangeDetectionStrategy, Component, OnInit, computed, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';

import { ApiError } from '../../core/models';
import { ResultFilters, ResultPage, ResultRow, ResultsApi } from '../../core/results';
import { stamp } from '../../core/format';

/**
 * The results screen: the account's own offers, narrowed by the filters above the table.
 *
 * Three things it is careful about. Every row shows where its numbers came from and when that reading was taken, because that is
 * the promise the product makes. A page that is not the whole answer says so and offers to narrow, rather than showing a short
 * list as if it were everything. And "nothing matched", "nothing stored yet" and "the search failed" are three different
 * messages, because they mean three different things to the person reading them.
 */
@Component({
  selector: 'app-results-page',
  imports: [FormsModule],
  templateUrl: './results-page.html',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class ResultsPage implements OnInit {
  private readonly api = inject(ResultsApi);

  protected readonly stamp = stamp;
  protected readonly rows = signal<ResultRow[]>([]);
  protected readonly more = signal(false);
  protected readonly cap = signal(0);
  protected readonly loading = signal(true);
  protected readonly error = signal('');
  protected readonly searched = signal(false);

  protected readonly filters = signal<ResultFilters>({});
  protected readonly name = signal('');
  protected readonly supplier = signal('');
  protected readonly category = signal('');
  protected readonly sku = signal('');
  protected readonly unit = signal('');
  protected readonly minPrice = signal<number | null>(null);
  protected readonly maxPrice = signal<number | null>(null);

  /** Whether any filter is set, so the empty state can say which of the two empty cases this is. */
  protected readonly narrowed = computed(() => {
    const current = this.filters();
    return Object.values(current).some((value) => value !== undefined && value !== null && value !== '');
  });

  ngOnInit(): void {
    this.search();
  }

  protected search(): void {
    const filters: ResultFilters = {
      supplier: this.supplier().trim() || undefined,
      category: this.category().trim() || undefined,
      sku: this.sku().trim() || undefined,
      name: this.name().trim() || undefined,
      unit: this.unit().trim() || undefined,
      minPrice: this.minPrice(),
      maxPrice: this.maxPrice(),
    };

    this.filters.set(filters);
    this.loading.set(true);
    this.error.set('');

    this.api.search(filters).subscribe({
      next: (page: ResultPage) => {
        this.rows.set(Array.isArray(page?.rows) ? page.rows : []);
        this.more.set(page?.more === true);
        this.cap.set(page?.cap ?? 0);
        this.searched.set(true);
        this.loading.set(false);
      },
      // The route answers its refusals as { error }: the screen shows that sentence when there is one.
      error: (failure: { error?: ApiError }) => {
        this.error.set(failure?.error?.error ?? 'مش قادرين نقرا النتائج دلوقتي.');
        this.loading.set(false);
      },
    });
  }

  protected clear(): void {
    this.name.set('');
    this.supplier.set('');
    this.category.set('');
    this.sku.set('');
    this.unit.set('');
    this.minPrice.set(null);
    this.maxPrice.set(null);
    this.search();
  }

  /** A price as it should read, or the honest word for one the source did not state. */
  protected price(row: ResultRow): string {
    if (row.price === null || row.price === undefined) {
      return 'مش معروف';
    }

    const amount = row.price.toFixed(2);
    return row.currency ? `${amount} ${row.currency}` : amount;
  }

  /** When the reading this row was taken from happened, or that there is none on record. */
  protected readAt(row: ResultRow): string {
    return row.readAt ? this.stamp(row.readAt) : 'مفيش قراءة مسجلة';
  }
}
