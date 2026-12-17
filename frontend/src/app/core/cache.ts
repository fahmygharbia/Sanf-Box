import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';

import { API_BASE } from './config';

/** One stored pack, as the cache route reports it. */
export interface CacheEntry {
  id: string;
  kind: string;
  source: string;
  builtAt: string;
  products: number;
  reader: string;
  docxBytes: number;
  pdfBytes: number;
  bytes: number;
}

/** The cache as the admin screen sees it. Admin-only on the server; this only asks. */
@Injectable({ providedIn: 'root' })
export class CacheApi {
  private readonly http = inject(HttpClient);

  list(): Observable<CacheEntry[]> {
    return this.http.get<CacheEntry[]>(`${API_BASE}/cache`);
  }

  /** Empties it. The answer is how many entries went, which the screen says out loud. */
  clear(): Observable<{ cleared: number }> {
    return this.http.delete<{ cleared: number }>(`${API_BASE}/cache`);
  }
}
