import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';

import { API_BASE } from './config';
import { BuildPackRequest, PackSummary, ProviderCredential, SaveProviderRequest } from './models';

/** The one place that knows the API's URLs. Nothing else in the screen calls HttpClient directly. */
@Injectable({ providedIn: 'root' })
export class PackApi {
  private readonly http = inject(HttpClient);

  build(request: BuildPackRequest): Observable<PackSummary> {
    return this.http.post<PackSummary>(`${API_BASE}/packs`, request);
  }

  /** Every provider credential that is stored, masked. The API has no route that returns a secret. */
  providers(): Observable<ProviderCredential[]> {
    return this.http.get<ProviderCredential[]>(`${API_BASE}/providers`);
  }

  saveProvider(provider: string, secret: string): Observable<ProviderCredential> {
    const request: SaveProviderRequest = { secret };
    return this.http.put<ProviderCredential>(`${API_BASE}/providers/${provider}`, request);
  }
}
