import { ChangeDetectionStrategy, Component, OnInit, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';

import { ApiError } from '../../core/models';
import { OrderBuild, OrderDraft, OrderReceiptRow, OrderRow, OrdersApi } from '../../core/orders';
import { arabicDigits, money, stamp, currencyMark, currencyCode } from '../../core/format';
import { TableWrap } from '../../core/table-wrap';
import { DialogComponent } from '../../shared/dialog';

/**
 * The pilot order screen: pick the package version being sold, pick the build it carries, type the amount, and place the order.
 *
 * Nothing here decides what an order is. The state, whether the download is open and what the amount means are the server's answers -
 * this screen collects the three things an operator knows and shows what came back. Placing an order delivers nothing: the buyer's link
 * exists once somebody has confirmed a payment by hand, which is the next step on this screen rather than something it does for them.
 */
@Component({
  selector: 'app-orders-page',
  templateUrl: './orders-page.html',
  imports: [FormsModule, TableWrap, DialogComponent],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class OrdersPage implements OnInit {
  private readonly api = inject(OrdersApi);

  protected readonly stamp = stamp;

  /** A price as this product prints one: Arabic-Indic digits and the currency beside them, the same rule every other screen uses. */
  protected readonly money = money;
  protected readonly orders = signal<OrderRow[]>([]);
  protected readonly receipts = signal<OrderReceiptRow[]>([]);
  protected readonly drafts = signal<OrderDraft[]>([]);
  protected readonly builds = signal<OrderBuild[]>([]);
  protected readonly loading = signal(true);
  protected readonly error = signal('');
  protected readonly notice = signal('');
  protected readonly placing = signal(false);

  protected readonly currencyMark = currencyMark;
  protected readonly arabicDigits = arabicDigits;
  protected readonly currencyCode = currencyCode;

  /** The order whose ending is being confirmed, and what the operator has typed so far. */
  protected readonly pending = signal<{ kind: 'confirm' | 'reject' | 'refund'; order: OrderRow } | null>(null);
  protected readonly acting = signal(false);
  protected readonly settlement = signal('');
  protected readonly verifiedBy = signal('');
  protected readonly reason = signal('');
  protected readonly amount = signal<number | null>(null);

  protected readonly chosen = signal<{ draftId: string; packId: string; amount: number | null; currency: string }>({
    draftId: '',
    packId: '',
    amount: null,
    currency: 'EGP',
  });

  ngOnInit(): void {
    this.load();
  }

  protected load(): void {
    this.loading.set(true);
    this.error.set('');

    this.api.list().subscribe({
      next: (answer) => {
        this.orders.set(answer.orders);
        this.loading.set(false);
        // The totals are the server's answer too: this screen never adds money up, it prints what the route returned.
        this.api.receipts().subscribe({
          next: (receipts) => this.receipts.set(receipts.receipts),
          error: () => this.receipts.set([]),
        });
      },
      // The API answers its refusals as { error }: the screen shows that sentence when there is one.
      error: (failure: { error?: ApiError }) => {
        this.error.set(failure?.error?.error ?? 'مش قادرين نجيب الطلبات دلوقتي.');
        this.loading.set(false);
      },
    });

    this.api.drafts().subscribe({
      next: (drafts) => this.drafts.set(drafts),
      error: () => this.drafts.set([]),
    });

    this.api.builds().subscribe({
      next: (answer) => this.builds.set(answer.packs),
      error: () => this.builds.set([]),
    });
  }

  /** Choosing a draft fills the amount from its approved price when there is one, so the two are never typed apart by accident. */
  protected chooseDraft(draftId: string): void {
    const draft = this.drafts().find((row) => row.id === draftId) ?? null;
    this.chosen.set({
      draftId,
      packId: this.chosen().packId,
      amount: draft?.approvedPrice ?? this.chosen().amount,
      currency: draft?.approvedPriceCurrency ?? this.chosen().currency,
    });
  }

  protected chooseBuild(packId: string): void {
    this.chosen.set({ ...this.chosen(), packId });
  }

  protected setAmount(amount: string): void {
    const value = Number(amount);
    this.chosen.set({ ...this.chosen(), amount: Number.isFinite(value) && amount !== '' ? value : null });
  }

  protected setCurrency(currency: string): void {
    this.chosen.set({ ...this.chosen(), currency });
  }

  protected place(): void {
    const chosen = this.chosen();
    if (!chosen.draftId || chosen.amount === null || !chosen.currency) {
      this.error.set('الطلب محتاج باقة وسعر وعملة.');
      return;
    }

    this.placing.set(true);
    this.error.set('');
    this.notice.set('');

    this.api
      .place({
        draftId: chosen.draftId,
        amount: chosen.amount,
        currency: chosen.currency,
        packId: chosen.packId === '' ? null : chosen.packId,
      })
      .subscribe({
        next: (order) => {
          this.placing.set(false);
          this.notice.set(`الطلب ${order.reference} اتسجل. مش هيتبعت للمشتري قبل ما تأكد الدفع.`);
          this.load();
        },
        error: (failure: { error?: ApiError }) => {
          this.placing.set(false);
          this.error.set(failure?.error?.error ?? 'الطلب مأسجلش. جرّب تاني.');
        },
      });
  }

  /** The state in the operator's words. The server sends the state; this is only how it reads on this screen. */
  protected stateWords(state: string): string {
    switch (state) {
      case 'Confirmed':
        return 'مدفوع ومتأكد';
      case 'Refunded':
        return 'اترد';
      case 'Rejected':
        return 'مرفوض';
      case 'Delivered':
        return 'اتسلّم';
      default:
        return 'مستني التأكيد';
    }
  }

  /** Confirming, refusing or refunding: the screen asks first, because none of the three can be undone. */
  protected ask(kind: 'confirm' | 'reject' | 'refund', order: OrderRow): void {
    this.error.set('');
    this.notice.set('');
    this.settlement.set('');
    this.verifiedBy.set('');
    this.reason.set('');
    this.amount.set(order.amount);
    this.pending.set({ kind, order });
  }

  protected closeDialog(): void {
    this.pending.set(null);
  }

  protected act(): void {
    const pending = this.pending();
    if (!pending || this.acting()) {
      return;
    }

    const reference = pending.order.reference;
    this.acting.set(true);
    this.error.set('');

    const done = {
      next: (order: OrderRow) => {
        this.acting.set(false);
        this.pending.set(null);
        this.notice.set(this.doneWords(pending.kind, order));
        this.load();
      },
      error: (failure: { error?: ApiError }) => {
        this.acting.set(false);
        this.error.set(failure?.error?.error ?? 'الحاجة دي مأسجلتش. جرّب تاني.');
      },
    };

    if (pending.kind === 'confirm') {
      this.api
        .confirm(reference, {
          settlementReference: this.settlement().trim(),
          amount: this.amount() ?? 0,
          verifiedBy: this.verifiedBy().trim(),
        })
        .subscribe(done);
      return;
    }

    if (pending.kind === 'reject') {
      this.api.reject(reference, this.reason().trim()).subscribe(done);
      return;
    }

    this.api
      .refund(reference, { amount: this.amount() ?? 0, reason: this.reason().trim(), by: this.verifiedBy().trim() })
      .subscribe(done);
  }

  /** What the screen says once the server has answered, in the buyer's and the operator's terms rather than the state's name. */
  private doneWords(kind: 'confirm' | 'reject' | 'refund', order: OrderRow): string {
    if (kind === 'confirm') {
      return `الطلب ${order.reference} اتأكد، والتنزيل اتفتح للمشتري.`;
    }

    if (kind === 'reject') {
      return `الطلب ${order.reference} اترفض، ومش هيتأكد تاني.`;
    }

    return `الطلب ${order.reference} اترد، والتنزيل اتقفل.`;
  }

}
