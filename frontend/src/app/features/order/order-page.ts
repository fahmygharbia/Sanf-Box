import { ChangeDetectionStrategy, Component, OnInit, inject, signal } from '@angular/core';
import { HttpClient, HttpErrorResponse } from '@angular/common/http';
import { ActivatedRoute } from '@angular/router';

import { arabicDigits, money, stamp } from '../../core/format';

/** What the buyer's page is told about their order. Nothing here is inferred: every field is the server's own answer. */
interface OrderFacts {
  reference: string;
  state: string;
  amount: number;
  currency: string;
  fileName?: string | null;
  ready: boolean;
  canDownload: boolean;
  downloadUsedAt?: string | null;
  downloadExpiresAt?: string | null;
  moneyDestination: string;
  supportAddress: string;
}

/**
 * The page a buyer opens with the link the operator sent, and no account.
 *
 * It prints what the order holds and what the owner configured: the amount, whether the file is ready, the one download, where the
 * money goes and who to ask. It computes none of it - the window, the spent grant and the state are the server's answers, so this
 * page cannot disagree with the record.
 */
@Component({
  selector: 'app-order-page',
  imports: [],
  templateUrl: './order-page.html',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class OrderPage implements OnInit {
  private readonly http = inject(HttpClient);
  private readonly route = inject(ActivatedRoute);

  protected readonly arabicDigits = arabicDigits;
  protected readonly money = money;
  protected readonly stamp = stamp;

  protected readonly order = signal<OrderFacts | null>(null);
  protected readonly loading = signal(true);
  protected readonly message = signal('');

  private readonly token = this.route.snapshot.paramMap.get('token') ?? '';

  ngOnInit(): void {
    this.http.get<OrderFacts>(`/api/orders/page/${encodeURIComponent(this.token)}`).subscribe({
      next: (order) => {
        this.order.set(order);
        this.loading.set(false);
      },
      error: (failure: HttpErrorResponse) => {
        this.message.set(failure?.error?.error ?? 'الصفحة دي مش متاحة دلوقتي. جرّب تاني بعد شوية.');
        this.loading.set(false);
      },
    });
  }

  protected get downloadUrl(): string {
    return `/api/orders/download/${encodeURIComponent(this.token)}`;
  }
}
