import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';

import { API_BASE } from './config';
import { JobRow } from './models';

/** The job queue as the admin screen sees it. Admin-only on the server; this only asks. */
@Injectable({ providedIn: 'root' })
export class JobsApi {
  private readonly http = inject(HttpClient);

  /** The newest jobs first, with what each one is, where it got to, and why it failed if it did. */
  list(limit = 100): Observable<{ count: number; jobs: JobRow[] }> {
    return this.http.get<{ count: number; jobs: JobRow[] }>(`${API_BASE}/jobs?limit=${limit}`);
  }
}
