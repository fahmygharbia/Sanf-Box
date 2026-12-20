import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';

import { API_BASE } from './config';

export type Visibility = 'Visible' | 'Hidden';

export type SourceKind = 'TelegramChannel' | 'Website' | 'DirectFile' | 'Manual';

export type SourceStatus = 'Proposed' | 'Qualified' | 'Denied' | 'Paused' | 'Expired' | 'Revoked';

/** One source of one supplier, as the directory keeps it. */
export interface DirectorySource {
  kind: SourceKind;
  value: string;

  /** What the row records. */
  status: SourceStatus;

  /** What that record means at this moment: a qualified source whose end date passed reads as Expired here. */
  state: SourceStatus;

  /** The last moment the authorization holds, or null for a source with no end date. */
  expiresAt: string | null;

  identityKey: string;
}

/** One supplier in the directory: who it is, how visible, and every source it has. */
export interface DirectoryEntry {
  id: string;
  title: string;
  visibility: Visibility;
  category: string | null;
  geography: string | null;
  tags: string[];
  sources: DirectorySource[];
}

/** One change to a supplier, with who did it, why, and when. */
export interface DirectoryAudit {
  action: string;
  sourceIdentityKey: string | null;
  actor: string;
  reason: string | null;
  at: string;
}

/**
 * The directory: every supplier with its sources, and the controls an admin has over them. These controls are enforced
 * where a build asks, not only here, so this screen shows the same rules the build obeys.
 */
@Injectable({ providedIn: 'root' })
export class DirectoryApi {
  private readonly http = inject(HttpClient);

  list(visibleOnly: boolean): Observable<DirectoryEntry[]> {
    return this.http.get<DirectoryEntry[]>(`${API_BASE}/directory?visible=${visibleOnly}`);
  }

  addSource(id: string, body: { kind: SourceKind; value: string; status: SourceStatus; reason: string; expiresAt?: string | null }): Observable<DirectorySource> {
    return this.http.post<DirectorySource>(`${API_BASE}/directory/${id}/sources`, body);
  }

  setSourceStatus(
    id: string,
    body: { identityKey: string; status: SourceStatus; reason: string; expiresAt?: string | null; reauthorising?: boolean },
  ): Observable<unknown> {
    return this.http.post(`${API_BASE}/directory/${id}/source-status`, body);
  }

  setVisibility(id: string, body: { visibility: Visibility; reason: string }): Observable<unknown> {
    return this.http.post(`${API_BASE}/directory/${id}/visibility`, body);
  }

  audit(id: string): Observable<DirectoryAudit[]> {
    return this.http.get<DirectoryAudit[]>(`${API_BASE}/directory/${id}/audit`);
  }
}
