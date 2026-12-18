import { ChangeDetectionStrategy, Component, OnInit, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';

import { ApiError } from '../../core/models';
import { QualityAction, QualityApi, QualityQueue, QualityRow } from '../../core/quality';
import { arabicDigits, stamp } from '../../core/format';
import { TableWrap } from '../../core/table-wrap';

/**
 * The exception queue: the rows a built pack flagged, across every pack, with what the product says is missing from each and
 * the four decisions a person can record about one.
 *
 * Two rules from the route are kept on the screen rather than smoothed over. A row whose decision nobody can read is shown
 * with its decision unknown, because dropping it would hide exactly the rows a decision was made about. And the page states
 * the three things that make a queue partial - unreadable packs, a list that stopped at the limit, a history nobody could
 * read - because a partial queue that looks complete is a queue somebody stops working.
 *
 * Every decision asks for a reason first: the record is what makes an override checkable later, so an action that would
 * prove nothing is not sent.
 */
@Component({
  selector: 'app-quality-page',
  imports: [FormsModule, TableWrap],
  templateUrl: './quality-page.html',
  changeDetection: ChangeDetectionStrategy.OnPush,
  // The three decisions stacked rather than in a row, and the reason column bounded: side by side they pushed the table wider
  // than the card, so the last column was clipped at every width and a person could not read the button they were aiming at.
  styles: [`
    .quality-table .why {
      max-width: 22rem;
    }

    .quality-table td:last-child .actions {
      flex-direction: column;
      align-items: stretch;
      gap: 0.25rem;
    }

    /*
      The product dims a disabled button to 0.6 opacity and sets the cursor to "progress", which reads as "busy" rather than
      "waiting on you". On the primary button that dimming is not visible enough to tell from enabled - the review could not
      tell, looking at the picture - so a button that is waiting for a reason says so: no fill, muted text, and a cursor that
      does not invite a click.
    */
    .state.warn .primary[disabled] {
      background: transparent;
      color: var(--muted);
      border: 1px dashed var(--line);
      opacity: 1;
      cursor: not-allowed;
    }
  `],
})
export class QualityPage implements OnInit {
  private readonly api = inject(QualityApi);

  protected readonly arabicDigits = arabicDigits;
  protected readonly stamp = stamp;

  protected readonly queue = signal<QualityQueue | null>(null);
  protected readonly loading = signal(true);
  protected readonly error = signal('');
  protected readonly notice = signal('');

  /** The row a decision is being taken about, and what is being decided. */
  protected readonly asking = signal<QualityRow | null>(null);
  protected readonly decision = signal<QualityAction>('Approve');
  protected readonly reason = signal('');
  protected readonly field = signal('');
  protected readonly newValue = signal('');
  protected readonly saving = signal(false);

  ngOnInit(): void {
    this.load();
  }

  protected load(): void {
    this.loading.set(true);
    this.error.set('');

    this.api.queue().subscribe({
      next: (answer) => {
        // A refusal or an unexpected shape is not a queue with nothing in it.
        this.queue.set(answer && Array.isArray(answer.rows) ? answer : null);
        this.loading.set(false);
        if (!answer || !Array.isArray(answer.rows)) {
          this.error.set('مقدرتش أقرأ الطابور.');
        }
      },
      error: (failure: { error?: ApiError }) => {
        this.queue.set(null);
        this.loading.set(false);
        this.error.set(failure?.error?.error ?? 'مقدرتش أقرأ الطابور.');
      },
    });
  }

  protected rows(): QualityRow[] {
    return this.queue()?.rows ?? [];
  }

  protected ask(row: QualityRow, action: QualityAction): void {
    this.asking.set(row);
    this.decision.set(action);
    this.reason.set('');
    this.field.set('');
    this.newValue.set(row.name ?? '');
    this.notice.set('');
    this.error.set('');
  }

  protected close(): void {
    this.asking.set(null);
  }

  /** True when the decision being taken changes a field, which needs the field and its new value as well as the reason. */
  protected correcting(): boolean {
    return this.decision() === 'Correct';
  }

  /**
   * Whether the button may be pressed. A reason is required by the server, and a correction also needs the field and what it
   * becomes - so the button stays shut until the answer would be accepted, rather than letting a person press something that
   * comes back refused. A form that offers a button it will reject is the kind of thing somebody notices.
   */
  protected canConfirm(): boolean {
    if (this.reason().trim().length === 0) {
      return false;
    }

    return !this.correcting() || (this.field().trim().length > 0 && this.newValue().trim().length > 0);
  }

  protected confirm(): void {
    const row = this.asking();
    if (!row) {
      return;
    }

    this.saving.set(true);
    this.error.set('');
    this.notice.set('');

    this.api
      .record({
        rowKey: row.rowKey,
        kind: this.decision(),
        reason: this.reason(),
        field: this.correcting() ? this.field() : null,
        newValue: this.correcting() ? this.newValue() : null,
      })
      .subscribe({
        next: () => {
          this.saving.set(false);
          this.close();
          this.notice.set('اتسجل القرار. الباقة الجاية هتمشي عليه.');
          this.load();
        },
        error: (failure: { error?: ApiError }) => {
          this.saving.set(false);
          this.error.set(failure?.error?.error ?? 'القرار ميتسجلش.');
        },
      });
  }

  /** The decision on a row in one word, including the case where nobody could read it. */
  protected decisionOf(row: QualityRow): string {
    if (row.suppressed === true) {
      return 'مش معروض';
    }

    if (row.approved === true) {
      return 'مقبول زي ما هو';
    }

    if (row.suppressed === null && row.approved === null) {
      return 'مش عارفين';
    }

    return 'لسه من غير قرار';
  }

  /** The row's status in the product's own words: the three the build records, and nothing invented for a fourth. */
  protected statusOf(row: QualityRow): string {
    switch (row.status) {
      case 'Valid':
        return 'سليم';
      case 'NeedsReview':
        return 'محتاج مراجعة';
      case 'Rejected':
        return 'مرفوض';
      default:
        return row.status;
    }
  }

  /**
   * Why a row is in the queue, in the words the report counts it by. The product's own sentence sits beside these rather than
   * being replaced by them: the sentence says what to do, these say what is missing.
   */
  protected problemLabel(problem: string): string {
    switch (problem) {
      case 'NoName':
        return 'من غير اسم';
      case 'NoPrice':
        return 'من غير سعر';
      case 'NoSku':
        return 'من غير كود';
      case 'NoUnitsPerCarton':
        return 'من غير عدد في الكرتونة';
      case 'TextOnly':
        return 'من النص بس، الصورة متقرتش';
      case 'NeedsReview':
        return 'محتاج مراجعة';
      default:
        return problem;
    }
  }

  /** A correction is shown as the field and what it became, in the field's own Arabic name rather than its key. */
  protected correctionsOf(row: QualityRow): string {
    const corrections = row.corrections;
    if (!corrections) {
      return '';
    }

    return Object.entries(corrections)
      .map(([name, value]) => `${this.fieldLabel(name)}: ${value}`)
      .join(' · ');
  }

  /** The keys as they were recorded, for the title attribute: the operator can still see the product's own field name. */
  protected rawCorrectionsOf(row: QualityRow): string {
    return Object.entries(row.corrections ?? {})
      .map(([name, value]) => `${name}: ${value}`)
      .join(' · ');
  }

  /** The reasons a row is in the queue, in one line: the pills said the same thing in more width than the table had. */
  protected problemsOf(row: QualityRow): string {
    return row.reasons.map((problem) => this.problemLabel(problem)).join(' · ');
  }

  /** A field's name in words. The recorded key is not Arabic and does not belong on this screen. */
  protected fieldLabel(name: string): string {
    switch (name.toLowerCase()) {
      case 'name':
        return 'الاسم';
      case 'price':
        return 'السعر';
      case 'sku':
        return 'الكود';
      case 'unitspercarton':
        return 'عدد الكرتونة';
      case 'unit':
        return 'الوحدة';
      case 'minimumorderquantity':
        return 'أقل كمية';
      default:
        return name;
    }
  }
}
