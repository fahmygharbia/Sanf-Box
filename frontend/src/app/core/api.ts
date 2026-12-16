import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';

import { API_BASE } from './config';
import { BuildPackRequest, BuildProgress, OcrReadiness, PackPlan, PackSummary, ProviderCredential, ProviderModel, SaveProviderRequest } from './models';

/** The one place that knows the API's URLs. Nothing else in the screen calls HttpClient directly. */
@Injectable({ providedIn: 'root' })
export class PackApi {
  private readonly http = inject(HttpClient);

  /** Starts a build and answers at once with its id: the work runs behind that id, not inside this call. */
  build(request: BuildPackRequest): Observable<{ buildId: string; status: string }> {
    return this.http.post<{ buildId: string; status: string }>(`${API_BASE}/packs`, request);
  }

  /** Stops a running build, so a closed page does not leave work running on the server. */
  cancelBuild(buildId: string): Observable<{ buildId: string; cancelled: boolean }> {
    return this.http.post<{ buildId: string; cancelled: boolean }>(`${API_BASE}/packs/${buildId}/cancel`, {});
  }

  /** How many posts the period holds, asked before the build. It stops counting at a hundred and says so. */
  countPosts(handle: string, days: number): Observable<{ estimated: number; postsPerDay: number; atLeast: boolean }> {
    return this.http.get<{ estimated: number; postsPerDay: number; atLeast: boolean }>(
      `${API_BASE}/channels/${encodeURIComponent(handle)}/count?days=${days}`,
    );
  }

  /** Where the running build has got to. The build itself is one long request; this is its window. */
  progress(buildId: string): Observable<BuildProgress> {
    return this.http.get<BuildProgress>(`${API_BASE}/packs/progress/${buildId}`);
  }

  /** What the local reader can do on this machine: the program, and each language it needs. */
  ocr(): Observable<OcrReadiness> {
    return this.http.get<OcrReadiness>(`${API_BASE}/ocr`);
  }

  /** The path the next build will take: the API's own answer, not the screen's guess. */
  plan(): Observable<PackPlan> {
    return this.http.get<PackPlan>(`${API_BASE}/packs/plan`);
  }

  /** Every provider credential that is stored, masked. The API has no route that returns a secret. */
  /**
   * Who answered and how, for the admin screen: the reader and the status, nothing of what the provider said.
   * Null fields mean the last build read its pictures fine.
   */
  providerProblem(): Observable<{ reader: string | null; status: number | null; at: string | null }> {
    return this.http.get<{ reader: string | null; status: number | null; at: string | null }>(
      `${API_BASE}/providers/problem`,
    );
  }

  providers(): Observable<ProviderCredential[]> {
    return this.http.get<ProviderCredential[]>(`${API_BASE}/providers`);
  }

  saveProvider(provider: string, secret: string): Observable<ProviderCredential> {
    const request: SaveProviderRequest = { secret };
    return this.http.put<ProviderCredential>(`${API_BASE}/providers/${provider}`, request);
  }

  /** What the provider offers, asked with the key that was just saved. */
  models(provider: string): Observable<ProviderModel[]> {
    return this.http.get<ProviderModel[]>(`${API_BASE}/providers/${provider}/models`);
  }

  /** Remembers the pick. The API checks it against the provider's own list before storing it. */
  saveModel(provider: string, model: string): Observable<{ provider: string; selectedModel: string | null; supportsVision: boolean }> {
    return this.http.put<{ provider: string; selectedModel: string | null; supportsVision: boolean }>(
      `${API_BASE}/providers/${provider}/model`,
      { model },
    );
  }
}
