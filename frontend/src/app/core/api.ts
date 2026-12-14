import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';

import { API_BASE } from './config';
import { BuildPackRequest, PackSummary } from './models';

/** The one place that knows the API's URLs. Nothing else in the screen calls HttpClient directly. */
@Injectable({ providedIn: 'root' })
export class PackApi {
  private readonly http = inject(HttpClient);

  build(request: BuildPackRequest): Observable<PackSummary> {
    return this.http.post<PackSummary>(`${API_BASE}/packs`, request);
  }
}
