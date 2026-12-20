import { ChangeDetectionStrategy, Component, OnInit, computed, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';

import { LanguageService } from '../../core/language';
import { ApiError } from '../../core/models';
import { ResultFilters, ResultPage, ResultRow, ResultsApi, ComparePage } from '../../core/results';
import { money, stamp } from '../../core/format';
import { contactKindWords, supplierMessage } from '../../core/contact-words';
import { SupplierContactRow, SuppliersApi } from '../../core/suppliers';
import { TableWrap } from '../../core/table-wrap';
import { DialogComponent } from '../../shared/dialog';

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
  imports: [DialogComponent, FormsModule, TableWrap],
  templateUrl: './results-page.html',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class ResultsPage implements OnInit {
  private readonly api = inject(ResultsApi);

  /** The screen's words and digits come from the interface language, so one switch turns the whole page. */
  protected readonly language = inject(LanguageService);

  /**
   * The columns of the results table, in the order they are read: one list, and both the heading row and every body row are
   * drawn from it. Two lists is how a heading and its cells end up describing different columns - a column added to one and
   * not the other moves every value under its neighbour's name, and the table still renders. The list is the only place the
   * order is written down.
   */
  protected readonly columns = [
    { key: 'pick', label: 'results.pickColumn' },
    { key: 'product', label: 'results.product' },
    { key: 'supplier', label: 'results.supplier' },
    { key: 'code', label: 'results.code' },
    { key: 'unit', label: 'results.unit' },
    { key: 'price', label: 'results.price' },
    { key: 'stock', label: 'results.stock' },
    { key: 'reading', label: 'results.reading' },
    { key: 'source', label: 'results.source' },
  ] as const;

  protected readonly stamp = stamp;
  protected readonly rows = signal<ResultRow[]>([]);
  protected readonly more = signal(false);
  protected readonly cap = signal(0);
  protected readonly unlinked = signal(0);

  /** The row whose picture is open, whether it loaded, and whether it is enlarged. */
  protected readonly viewing = signal<ResultRow | null>(null);

  private readonly suppliers = inject(SuppliersApi);

  /** The row the operator is writing to a supplier about, the contacts that supplier published or that somebody recorded, and the message. */
  protected readonly contacting = signal<ResultRow | null>(null);
  protected readonly contactRows = signal<SupplierContactRow[]>([]);
  protected readonly contactState = signal('');
  protected readonly contactMessage = signal('');
  protected readonly contactCopied = signal(false);
  protected readonly pictureFailed = signal(false);
  protected readonly zoomed = signal(false);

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
      },
      // The route answers its refusals as { error }: the screen shows that sentence when there is one.
      error: (failure: { error?: ApiError }) => {
        this.error.set(failure?.error?.error ?? this.language.t('results.loadFailed'));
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

  /**
   * Opens the contact panel for a row. The suggested words name the product and carry its source link, and the operator can change them -
   * nothing is sent from here: the panel opens a channel with the words already in it, which is the most this product may do.
   */
  protected openContact(row: ResultRow): void {
    this.contacting.set(row);
    this.contactRows.set([]);
    this.contactState.set('loading');
    this.contactCopied.set(false);
    // The source is a link when the row came from a website and a handle when it came from a channel, so only an address goes in the words.
    const link = row.source && /^https?:/i.test(row.source) ? `\n${row.source}` : '';
    this.contactMessage.set(supplierMessage(row.title || row.sku || this.language.t('results.product'), link));
    this.loadContacts();
  }

  /** Asks the server for the contacts with the current words, because the link with the message in it is the server's to build. */
  protected loadContacts(): void {
    const row = this.contacting();
    if (!row) {
      return;
    }

    this.contactState.set('loading');
    this.suppliers.contacts(row.supplierId, this.contactMessage()).subscribe({
      next: (answer) => {
        this.contactRows.set(answer.contacts);
        this.contactState.set(answer.state);
      },
      error: (error: { error?: ApiError }) => {
        this.contactState.set('failed');
        this.error.set(error?.error?.error ?? this.language.t('results.contactsReadFailed'));
      },
    });
  }

  protected closeContact(): void {
    this.contacting.set(null);
    this.contactRows.set([]);
  }

  /** The kind in the operator's words, from the one mapping both screens read. */
  protected contactKind(kind: string): string {
    return contactKindWords(kind, this.language.language());
  }

  protected copyMessage(): void {
    navigator.clipboard?.writeText(this.contactMessage()).then(() => this.contactCopied.set(true), () => this.contactCopied.set(false));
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

  /**
   * A price as it should read, or the honest word for one the source did not state. Through `money`, not through `toFixed`: this
   * table printed "576.00 EGP" in Latin digits beside a date in Arabic-Indic, which is the same two-number-systems defect the
   * exports had, and it came from the same cause - a second formatting rule beside the shared one.
   */
  protected price(row: ResultRow): string {
    if (row.price === null || row.price === undefined) {
      return this.language.t('results.unknown');
    }

    return money(row.price, row.currency);
  }

  /** When the reading this row was taken from happened, or that there is none on record. */
  protected readAt(row: ResultRow): string {
    return row.readAt ? this.stamp(row.readAt) : this.language.t('results.noReading');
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
        this.compareError.set(failure?.error?.error ?? this.language.t('results.compareFailed'));
        this.comparing.set(false);
      },
    });
  }
}
