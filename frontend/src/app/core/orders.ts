import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';

import { API_BASE } from './config';

/** A package draft as the drafts route answers it: what an order is placed against, with the version it records. */
export interface OrderDraft {
  id: string;
  supplierId: string;
  version: number;
  rowCap: number;
  approvedPrice: number | null;
  approvedPriceCurrency: string | null;
  hasApprovedPrice: boolean;
}

/** A build this account can sell from, as the recent-packs route answers it. */
export interface OrderBuild {
  id: string;
  kind: string;
  value: string;
  builtAt: string;
  productCount: number;
  docxBytes: number;
  pdfBytes: number;
}

/** One order as the orders route answers it. The state is the server's, not something this screen decides. */
export interface OrderRow {
  reference: string;
  state: string;
  draftId: string;
  version: number;
  amount: number;
  currency: string;
  placedAt: string;
  confirmedAt: string | null;
  rejectedAt: string | null;
  rejectionReason: string | null;
  downloadExpiresAt: string | null;
  canDownload: boolean;
}

/** What the operator types to place one. A draft is required because the order records the draft's version. */
export interface PlaceOrder {
  draftId: string;
  amount: number;
  currency: string;
  packId?: string | null;
}

/** One currency's takings: what settled, what was given back and the difference. Kept apart so a refund never reads as a discount. */
export interface OrderReceiptRow {
  currency: string;
  orders: number;
  confirmed: number;
  gross: number;
  refunded: number;
  kept: number;
}

/**
 * The pilot order routes as the operator's screen sees them. Every rule about an order - what state it is in, whether its download is
 * open, what it costs - is the server's answer; this only asks and shows.
 */
@Injectable({ providedIn: 'root' })
export class OrdersApi {
  private readonly http = inject(HttpClient);

  list(): Observable<{ orders: OrderRow[] }> {
    return this.http.get<{ orders: OrderRow[] }>(`${API_BASE}/orders`);
  }

  place(order: PlaceOrder): Observable<OrderRow> {
    return this.http.post<OrderRow>(`${API_BASE}/orders`, order);
  }

  drafts(): Observable<OrderDraft[]> {
    return this.http.get<OrderDraft[]>(`${API_BASE}/packages/drafts`);
  }

  /** The account's takings, one row per currency, answered by the server so the screen never adds money up itself. */
  receipts(): Observable<{ receipts: OrderReceiptRow[] }> {
    return this.http.get<{ receipts: OrderReceiptRow[] }>(`${API_BASE}/orders/receipts`);
  }

  /** The builds this account may sell from. Account-scoped on the server; a build that is not this account's is never returned. */
  builds(): Observable<{ packs: OrderBuild[] }> {
    return this.http.get<{ packs: OrderBuild[] }>(`${API_BASE}/packs/recent`);
  }
}
