import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';

import { API_BASE } from './config';
import { PackSummary } from './models';

export type SupplierKind = 'telegram' | 'website';

/** One supplier, as the API keeps it. */
export interface Supplier {
  id: string;
  kind: SupplierKind;
  value: string;
  title: string;
  tags: string[];
  createdAt: string;
}

@Injectable({ providedIn: 'root' })
export class SuppliersApi {
  private readonly http = inject(HttpClient);

  list(kind: SupplierKind, query: string): Observable<Supplier[]> {
    const params = new URLSearchParams({ kind });
    if (query.trim()) {
      params.set('q', query.trim());
    }

    return this.http.get<Supplier[]>(`${API_BASE}/suppliers?${params.toString()}`);
  }

  create(body: { kind: SupplierKind; value: string; title: string; tags: string[] }): Observable<Supplier> {
    return this.http.post<Supplier>(`${API_BASE}/suppliers`, body);
  }

  update(id: string, body: { title: string; tags: string[] }): Observable<Supplier> {
    return this.http.put<Supplier>(`${API_BASE}/suppliers/${id}`, body);
  }

  /** Pulls this supplier's data and hands back the files. Spends one of the account's tries. */
  download(id: string): Observable<PackSummary> {
    return this.http.post<PackSummary>(`${API_BASE}/suppliers/${id}/download`, {});
  }

  remove(id: string): Observable<unknown> {
    return this.http.delete(`${API_BASE}/suppliers/${id}`);
  }
}
