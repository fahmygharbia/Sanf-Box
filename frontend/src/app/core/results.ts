import { HttpClient, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';

import { API_BASE } from './config';

/** What a person is looking for. Every field is optional; the ones that are set narrow together. */
export interface ResultFilters {
  supplier?: string;
  category?: string;
  sku?: string;
  name?: string;
  unit?: string;
  minPrice?: number | null;
  maxPrice?: number | null;
}

/**
 * One result row, with the two facts that must never be dropped from it: where the numbers came from, and when that reading
 * was taken. The API sends them per row, so a screen cannot show a price without the evidence behind it.
 */
export interface ResultRow {
  offerId: string;
  supplierId: string;

  /** The supplier's name. Null when its row is gone, and the screen says so rather than printing the id as a name. */
  supplier: string | null;
  productId: string | null;
  title: string | null;
  category: string | null;
  sku: string | null;
  variant: string | null;
  unit: string | null;
  price: number | null;
  currency: string | null;
  stock: string;
  stockQuantity: number | null;
  readAt: string | null;
  source: string | null;
}

/** The page, and whether the search found more than it. */
export interface ResultPage {
  cap: number;
  more: boolean;

  /**
   * How many of the account's offers carry no product. The name and category filters narrow through the product, so those
   * rows cannot appear in a filtered answer: the screen says how many there are instead of returning fewer rows than the
   * person has.
   */
  unlinked?: number;

  rows: ResultRow[];
}

/**
 * The comparison: the rows that were found, and the ids that were not. A row that was picked and is missing has to be
 * reported rather than dropped, so the screen can say that the comparison is smaller than the selection.
 */
export interface ComparePage {
  requested: number;
  found: number;
  missing: string[];
  rows: ResultRow[];
}

@Injectable({ providedIn: 'root' })
export class ResultsApi {
  private readonly http = inject(HttpClient);

  search(filters: ResultFilters): Observable<ResultPage> {
    let params = new HttpParams();
    const add = (key: string, value: string | number | null | undefined) => {
      if (value === null || value === undefined || value === '') {
        return;
      }
      params = params.set(key, String(value));
    };

    add('supplier', filters.supplier);
    add('category', filters.category);
    add('sku', filters.sku);
    add('name', filters.name);
    add('unit', filters.unit);
    add('minPrice', filters.minPrice ?? null);
    add('maxPrice', filters.maxPrice ?? null);

    return this.http.get<ResultPage>(`${API_BASE}/catalogue/results`, { params });
  }

  /**
   * The address of one offer's picture. The browser sends the session cookie with it, so the API decides; there is no route that
   * lists pictures, which is the point - one picture at a time is what the plan allows.
   */
  picture(offerId: string, download = false): string {
    const path = `${API_BASE}/catalogue/offers/${encodeURIComponent(offerId)}/picture`;
    return download ? `${path}?download=1` : path;
  }

  /** The picked rows, side by side. The API refuses fewer than two and more than four, and says which ids were not found. */
  compare(offerIds: string[]): Observable<ComparePage> {
    const params = new HttpParams().set('ids', offerIds.join(','));
    return this.http.get<ComparePage>(`${API_BASE}/catalogue/compare`, { params });
  }
}
