import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';

import { API_BASE } from './config';

/** One contact as the API sends it, with the link it built from the stored value, or null when there is nothing to open. */
export interface SupplierContactView {
  kind: string;
  value: string;
  link: string | null;
}

/**
 * A supplier's contacts as of its newest reading. `state` is what keeps the two empties apart: `read` with no contacts means
 * the page was read and publishes none, `never-read` means nobody has read it yet - a reason to go read, not a dead end.
 */
export interface SupplierContactsView {
  supplierId: string;
  state: 'read' | 'never-read';
  readAt: string | null;
  source: string | null;
  contacts: SupplierContactView[];
}

@Injectable({ providedIn: 'root' })
export class ContactsApi {
  private readonly http = inject(HttpClient);

  read(supplierId: string): Observable<SupplierContactsView> {
    return this.http.get<SupplierContactsView>(`${API_BASE}/suppliers/${encodeURIComponent(supplierId)}/contacts`);
  }
}
