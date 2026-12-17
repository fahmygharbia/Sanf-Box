import { ChangeDetectionStrategy, Component, ElementRef, HostListener, OnInit, ViewChild, computed, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';

import { ApiError } from '../../core/models';
import { ResultFilters, ResultPage, ResultRow, ResultsApi, ComparePage } from '../../core/results';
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
  protected readonly unlinked = signal(0);

  /**
   * Whether the table is wider than the box that holds it. A table that is silently cut at the card's edge looks broken, so
   * the wrapper fades at the edge it is hiding and the screen says which way to drag. Measured, not assumed: at 1440 the table
   * fits and nothing is shown.
   */
  protected readonly tableOverflows = signal(false);

  /** The row whose picture is open, whether it loaded, and whether it is enlarged. */
  protected readonly viewing = signal<ResultRow | null>(null);
  protected readonly pictureFailed = signal(false);
  protected readonly zoomed = signal(false);

  @ViewChild('tableWrap') private tableWrap?: ElementRef<HTMLElement>;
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

  /**
   * How many rows a comparison takes: two is the fewest that compares, four is where the columns stop being readable. The
   * API enforces the same bound, so this only keeps the screen from offering something the route will refuse.
   */
  protected readonly maxCompare = 4;

  protected readonly selected = signal<string[]>([]);
  protected readonly compared = signal<ResultRow[]>([]);
  protected readonly missing = signal<string[]>([]);
  protected readonly compareError = signal('');
  protected readonly comparing = signal(false);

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

    // A comparison belongs to the rows it was made from: a new search makes the old selection stale, so it goes with it.
    this.clearSelection();

    this.api.search(filters).subscribe({
      next: (page: ResultPage) => {
        this.rows.set(Array.isArray(page?.rows) ? page.rows : []);
        this.more.set(page?.more === true);
        this.cap.set(page?.cap ?? 0);
        this.unlinked.set(page?.unlinked ?? 0);
        this.searched.set(true);
        this.loading.set(false);

        // After the rows are in the DOM, not before: the widths are only real once the table exists.
        setTimeout(() => this.measureTable(), 0);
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

  protected picture(row: ResultRow, download = false): string {
    return this.api.picture(row.offerId, download);
  }

  protected openPicture(row: ResultRow): void {
    this.pictureFailed.set(false);
    this.zoomed.set(false);
    this.viewing.set(row);
  }

  protected closePicture(): void {
    this.viewing.set(null);
    this.pictureFailed.set(false);
    this.zoomed.set(false);
  }

  /** A picture that is not stored is a fact about the row, not an error: the panel says so. */
  protected pictureMissing(): void {
    this.pictureFailed.set(true);
  }

  @HostListener('window:resize')
  protected measureTable(): void {
    const element = this.tableWrap?.nativeElement;
    this.tableOverflows.set(element ? element.scrollWidth > element.clientWidth + 1 : false);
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

  protected isSelected(offerId: string): boolean {
    return this.selected().includes(offerId);
  }

  /** Whether another row may be added to the selection. */
  protected canPick(): boolean {
    return this.selected().length < this.maxCompare;
  }

  protected toggle(offerId: string): void {
    const current = this.selected();
    if (current.includes(offerId)) {
      this.selected.set(current.filter((id) => id !== offerId));
      return;
    }

    if (current.length >= this.maxCompare) {
      return;
    }

    this.selected.set([...current, offerId]);
  }

  protected clearSelection(): void {
    this.selected.set([]);
    this.compared.set([]);
    this.missing.set([]);
    this.compareError.set('');
  }

  protected compare(): void {
    const ids = this.selected();
    if (ids.length < 2) {
      return;
    }

    this.comparing.set(true);
    this.compareError.set('');

    this.api.compare(ids).subscribe({
      next: (page: ComparePage) => {
        this.compared.set(Array.isArray(page?.rows) ? page.rows : []);
        this.missing.set(Array.isArray(page?.missing) ? page.missing : []);
        this.comparing.set(false);
      },
      error: (failure: { error?: ApiError }) => {
        this.compared.set([]);
        this.missing.set([]);
        this.compareError.set(failure?.error?.error ?? 'مش قادرين نعمل المقارنة دلوقتي.');
        this.comparing.set(false);
      },
    });
  }
}
