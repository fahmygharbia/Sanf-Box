import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';

import { API_BASE } from './config';

/**
 * One row waiting for a decision, as the queue route reports it. `sentence` is the product's own words for what the row is
 * missing, so the screen never writes a second explanation beside it.
 */
export interface QualityRow {
  packId: string;
  source: string | null;
  builtAt: string;
  rowKey: string;
  position: number;
  name: string | null;
  status: string;
  sentence: string;
  reasons: string[];
  /** null means nobody has decided; the queue distinguishes "not decided" from "decided no". */

  suppressed: boolean | null;
  approved: boolean | null;
  corrections: Record<string, string> | null;
}

/**
 * The queue, and what it is worth. The three facts beside the rows are the reason this shape is not an array: a pack the
 * page could not read, a list that stopped at the limit and a decision history nobody could read all look exactly like an
 * empty queue if the screen does not say them.
 */
export interface QualityQueue {
  historyKnown: boolean;
  count: number;
  unreadablePacks: number;
  truncated: boolean;
  rows: QualityRow[];
}

/** What a person decided about a row. The four the product records, and no others. */
export type QualityAction = 'Approve' | 'Correct' | 'Suppress' | 'Restore';

/** One decision, as the route takes it. A correction carries the field and what it becomes. */
export interface QualityDecision {
  rowKey: string;
  kind: QualityAction;
  reason: string;
  field?: string | null;
  oldValue?: string | null;
  newValue?: string | null;
}

/** The exception queue and the decisions about it. Admin-only on the server; this only asks. */
@Injectable({ providedIn: 'root' })
export class QualityApi {
  private readonly http = inject(HttpClient);

  queue(): Observable<QualityQueue> {
    return this.http.get<QualityQueue>(`${API_BASE}/quality/queue`);
  }

  /** Records one decision. The server refuses a decision with no reason, so the screen asks for one first. */
  record(decision: QualityDecision): Observable<unknown> {
    return this.http.post(`${API_BASE}/quality/actions`, decision);
  }
}
