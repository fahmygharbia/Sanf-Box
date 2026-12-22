import { ChangeDetectionStrategy, Component, OnInit, computed, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute, Router } from '@angular/router';

import { stamp } from '../../core/format';
import { ImportsApi, ImportOutcome, ImportRun, ManualProductResult } from '../../core/imports';
import { LanguageService } from '../../core/language';
import { ApiError } from '../../core/models';
import { Supplier, SuppliersApi } from '../../core/suppliers';
import { TableWrap } from '../../core/table-wrap';

/** The three jobs this screen does, one panel at a time. */
type ImportPanel = 'file' | 'product' | 'pictures';

/** The fields a typed product carries, as the form holds them - every one a string, because a form is text until the API reads it. */
interface ManualDraft {
  title: string;
  sku: string;
  category: string;
  unitPrice: string;
  cartonPrice: string;
  currency: string;
  unit: string;
  unitsPerCarton: string;
  minimumOrder: string;
}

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
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);

  protected readonly stamp = stamp;

  /** The screen's words and digits come from the interface language, so one switch turns the whole page. */
  protected readonly language = inject(LanguageService);

  /**
   * The three ways in, one at a time. All three open at once made the page a screen and a half of scrolling before an
   * operator reached the history, and the three jobs have nothing to do with each other: a file to read, a product to type,
   * a batch of pictures to send. The panel is in the address, so a link can open the one somebody needs and a capture can
   * photograph each of them.
   */
  protected readonly panel = signal<ImportPanel>('file');
  protected readonly historyOpen = signal(false);

  protected readonly suppliers = signal<Supplier[]>([]);
  protected readonly supplierId = signal('');
  protected readonly file = signal<File | null>(null);
  protected readonly previewing = signal(false);
  protected readonly committing = signal(false);
  protected readonly outcome = signal<ImportOutcome | null>(null);
  protected readonly error = signal('');
  protected readonly notice = signal('');
  protected readonly runs = signal<ImportRun[]>([]);

  /** A product typed in by hand. The name is the only field the route insists on, so the form asks for it and offers the rest. */
  protected readonly draft = signal<ManualDraft>({
    title: '',
    sku: '',
    category: '',
    unitPrice: '',
    cartonPrice: '',
    currency: 'EGP',
    unit: '',
    unitsPerCarton: '',
    minimumOrder: '',
  });
  protected readonly draftImage = signal<File | null>(null);
  protected readonly savingProduct = signal(false);
  protected readonly productNote = signal('');
  protected readonly productError = signal('');
  protected readonly productFaults = signal<string[]>([]);
  /** Kept for support rather than shown: the two rows the last typed product created. */
  protected readonly lastProductIds = signal<string[]>([]);

  /** A batch of pictures, each becoming a product whose name comes from its file name. */
  protected readonly batch = signal<File[]>([]);
  protected readonly sendingBatch = signal(false);
  protected readonly batchNote = signal('');
  protected readonly batchError = signal('');
  protected readonly batchFaults = signal<string[]>([]);

  ngOnInit(): void {
    this.panel.set(this.panelFromUrl());
    this.loadSuppliers();
    this.loadRuns();
  }

  protected choose(panel: ImportPanel): void {
    if (this.panel() === panel) {
      return;
    }

    this.panel.set(panel);
    void this.router.navigate([], { relativeTo: this.route, queryParams: { panel }, queryParamsHandling: 'merge' });
  }

  private panelFromUrl(): ImportPanel {
    const wanted = this.route.snapshot.queryParamMap.get('panel');
    return wanted === 'product' || wanted === 'pictures' ? wanted : 'file';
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
        error: (failure: { error?: ApiError }) => this.error.set(this.serverError(failure?.error?.error, 'import.suppliersUnreadable')),
      }),
      error: (failure: { error?: ApiError }) => this.error.set(this.serverError(failure?.error?.error, 'import.suppliersUnreadable')),
    });
  }

  protected loadRuns(): void {
    this.imports.list().subscribe({
      next: (runs) => this.runs.set(runs),
      // The list is a convenience; a failure to read it must not hide the form that does the work.
      error: () => this.runs.set([]),
    });
  }

  /** The chosen file's name, so the form can say which file it is about to read instead of leaving the browser to say "No file chosen". */
  protected readonly chosenFileName = signal('');

  protected chooseFile(event: Event): void {
    const input = event.target as HTMLInputElement;
    this.file.set(input.files && input.files.length > 0 ? input.files[0] : null);
    this.chosenFileName.set(this.file()?.name ?? '');
    this.outcome.set(null);
    this.notice.set('');
    this.error.set('');
  }

  /** Reads and maps the file without storing anything. The answer carries every fault, so nothing is discovered later. */
  protected preview(): void {
    const file = this.file();
    if (!file || !this.supplierId()) {
      this.error.set(this.language.t('import.pickSupplierAndFile'));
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
        this.error.set(this.serverError(failure?.error?.error, 'import.fileUnreadable'));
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
        this.notice.set(this.language.t('import.savedRows', { count: committed.committed }));
        this.committing.set(false);
        this.loadRuns();
      },
      error: (failure: { error?: ApiError }) => {
        this.error.set(this.serverError(failure?.error?.error, 'import.saveFailed'));
        this.committing.set(false);
      },
    });
  }

  /**
   * The one rule for a fault's sentence, on every path: a row fault reads "the field's word: the reason" and a file fault is
   * its own sentence. The word comes from the server with the fault, so no path has to know a payload's vocabulary - and a path
   * that printed only the reason would be the same defect as one that printed the raw key.
   *
   * The server writes those sentences in Arabic only. An English screen printing them mid-sentence reads as a translation bug
   * rather than as a server message, so it says what the server did and names the code it used, while the Arabic screen keeps
   * the server's own words.
   */
  private faultSentence(fault: { code?: string; fieldLabel: string; detail: string }): string {
    return this.language.isArabic()
      ? `${fault.fieldLabel}: ${fault.detail}`
      : this.language.t('import.serverRowRefusal', { code: fault.code || '—' });
  }

  /** A file fault's sentence, by the same rule: the server's words in Arabic, its code in English. */
  protected serverFault(detail: string, code: string): string {
    return this.language.isArabic() ? detail : this.language.t('import.serverRefusal', { code: code || '—' });
  }

  /** A refusal the server sent without a fault list: its own words in Arabic, the screen's own sentence in English. */
  private serverError(error: string | undefined, fallbackKey: string): string {
    return this.language.isArabic() && error ? error : this.language.t(fallbackKey);
  }

  /** One field of the typed product, so the form does not need a signal per input. */
  protected setField(field: keyof ManualDraft, value: string): void {
    this.draft.set({ ...this.draft(), [field]: value });
  }

  /** The chosen picture's name, so the form says which one it will send instead of leaving the browser to say "No file chosen". */
  protected readonly draftImageName = signal('');

  protected chooseProductImage(event: Event): void {
    const input = event.target as HTMLInputElement;
    this.draftImage.set(input.files && input.files.length > 0 ? input.files[0] : null);
    this.draftImageName.set(this.draftImage()?.name ?? '');
  }

  /**
   * Saves the typed product. A refusal carries the route's own reasons - a name that is missing, a price that is not a
   * number - and they are shown as they came rather than translated into a single "it failed".
   */
  protected saveProduct(): void {
    const draft = this.draft();
    this.savingProduct.set(true);
    this.productError.set('');
    this.productNote.set('');
    this.productFaults.set([]);

    this.imports
      .createProduct({ supplierId: this.supplierId(), ...draft }, this.draftImage())
      .subscribe({
        next: (result: ManualProductResult) => {
          this.lastProductIds.set([result.productId ?? '', result.offerId ?? '']);
          // The ids are not something a person reads, so the sentence says what happened rather than which opaque row it was.
          this.productNote.set(this.language.t('import.productRecorded'));
          this.savingProduct.set(false);
          this.draft.set({ ...draft, title: '', sku: '', category: '', unitPrice: '', cartonPrice: '', unitsPerCarton: '', minimumOrder: '' });
          this.draftImage.set(null);
          this.loadRuns();
        },
        error: (failure: { error?: ManualProductResult }) => {
          const body = failure?.error;
          this.productError.set(this.serverError(body?.error, 'import.productFailed'));
          this.productFaults.set([
            ...(body?.faults ?? []).map((fault) => this.serverFault(fault.detail, fault.code)),
            ...(body?.rowFaults ?? []).map((fault) => this.faultSentence(fault)),
          ]);
          this.savingProduct.set(false);
        },
      });
  }

  /** How many pictures are chosen, because a batch can be twenty and the browser would say "20 files" in English. */
  protected readonly batchNames = computed(() => {
    const count = this.batch().length;
    return count === 0 ? this.language.t('import.noPicturesChosen') : this.counted(count, 'import.pictureOneChosen', 'import.picturesChosen');
  });

  protected chooseBatch(event: Event): void {
    const input = event.target as HTMLInputElement;
    this.batch.set(input.files ? [...input.files] : []);
  }

  /** Sends the batch. Each picture that is refused is named with its reason; the rest still goes in. */
  protected sendBatch(): void {
    if (this.batch().length === 0 || !this.supplierId()) {
      this.batchError.set(this.language.t('import.pickSupplierAndPictures'));
      return;
    }

    this.sendingBatch.set(true);
    this.batchError.set('');
    this.batchNote.set('');
    this.batchFaults.set([]);

    this.imports.createFromPictures(this.supplierId(), this.batch()).subscribe({
      next: (outcome) => {
        this.batchNote.set(this.language.t('import.batchMade', { saved: outcome.committed, rows: outcome.rows }));
        this.batchFaults.set([
          ...outcome.faults.map((fault) => this.serverFault(fault.detail, fault.code)),
          ...outcome.rowFaults.map((fault) => this.faultSentence(fault)),
        ]);
        this.sendingBatch.set(false);
        this.batch.set([]);
        this.loadRuns();
      },
      error: (failure: { error?: { error?: string; faults?: { code: string; detail: string }[]; rowFaults?: { code?: string; field: string; fieldLabel: string; detail: string }[] } }) => {
        const body = failure?.error;
        this.batchError.set(this.serverError(body?.error, 'import.picturesFailed'));
        this.batchFaults.set([
          ...(body?.faults ?? []).map((fault) => this.serverFault(fault.detail, fault.code)),
          ...(body?.rowFaults ?? []).map((fault) => this.faultSentence(fault)),
        ]);
        this.sendingBatch.set(false);
      },
    });
  }

  /**
   * What the commit will do, in the operator's words. `rows` is the number the API will save - it already excludes the rows it
   * refused - so the sentence never subtracts twice, which is what it did while the table showed one number and the sentence
   * another.
   */
  protected commitSentence(): string {
    const outcome = this.outcome();
    if (!outcome) {
      return '';
    }

    const refused = this.refusedRows().length;
    return refused > 0
      ? this.language.t('import.commitWithRefused', { saved: this.rowsText(outcome.rows), refused: this.rowsText(refused) })
      : this.language.t('import.commitOnly', { saved: this.rowsText(outcome.rows) });
  }

  /** The file's line numbers the API refused, one entry each however many faults a row carries. */
  protected refusedRows(): number[] {
    const outcome = this.outcome();
    return outcome ? [...new Set(outcome.rowFaults.map((fault) => fault.row))].sort((left, right) => left - right) : [];
  }

  /**
   * The table's rows: the ones that will be saved, and the ones that will not, in file order.
   *
   * The API drops a refused row from the preview rather than sending it with a fault, so a table built from the preview alone
   * could never show the reason the sentence was counting - it promised a row it would refuse and never said which. A refused
   * row is added here by its line number with its reasons, and its values are left blank because the API does not send a row
   * it will not save.
   */
  protected tableRows(): {
    row: number;
    title: string | null;
    sku: string | null;
    unitPrice: string | null;
    cartonPrice: string | null;
    unit: string | null;
    problems: string[];
    refused: boolean;
  }[] {
    const outcome = this.outcome();
    if (!outcome) {
      return [];
    }

    const saved = outcome.preview.map((row) => ({
      row: row.row,
      title: row.title,
      sku: row.sku,
      unitPrice: row.unitPrice,
      cartonPrice: row.cartonPrice,
      unit: row.unit,
      problems: [] as string[],
      refused: false,
    }));

    // A row the API both previewed and refused would be listed twice; the preview wins, because it carries the values.
    const previewed = new Set(outcome.preview.map((row) => row.row));
    const refused = this.refusedRows().filter((number) => !previewed.has(number)).map((number) => ({
      row: number,
      title: null,
      sku: null,
      unitPrice: null,
      cartonPrice: null,
      unit: null,
      problems: outcome.rowFaults
        .filter((fault) => fault.row === number)
        .map((fault) => this.faultSentence(fault)),
      refused: true,
    }));

    return [...saved, ...refused].sort((left, right) => left.row - right.row);
  }

  /** A count with the word it counts, in the language's own plural: "4 rows" in English, "٤ صف" in Arabic. */
  private counted(value: number, one: string, many: string): string {
    return this.language.t(value === 1 ? one : many, { count: value });
  }

  /** Rows, counted in the operator's words. */
  protected rowsText(value: number): string {
    return this.counted(value, 'import.rowOne', 'import.rows');
  }

  protected stateLabel(state: string | null): string {
    switch (state) {
      case 'Previewed':
        return this.language.t('import.statePreviewed');
      case 'Committed':
        return this.language.t('import.stateCommitted');
      default:
        return state ?? '—';
    }
  }
}
