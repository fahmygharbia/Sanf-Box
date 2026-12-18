import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';

import { API_BASE } from './config';

/**
 * The admin's settings, including the one the cache screen owns: how long a stored pack is served. The API answers with
 * three numbers for that one - what he set, the default this deployment was configured with, and the one in force - because
 * "which one is running" is the question the screen has to answer without making him guess.
 */
export interface SettingsView {
  tableSampleSize: number;
  countEmptySearches: boolean;
  localOnly: boolean;
  geminiEnabled: boolean;
  cloudflareEnabled: boolean;
  supplierCacheHours: number | null;
  supplierCacheHoursDefault: number;
  supplierCacheHoursInForce: number;
  cacheHoursRange: { min: number; max: number };
  sampleSizeRange: { min: number; max: number };
}

/** The whole settings row, which is what the save route takes: it replaces the row, so every field goes back. */
export interface SettingsBody {
  tableSampleSize: number;
  countEmptySearches: boolean;
  localOnly: boolean;
  geminiEnabled: boolean;
  cloudflareEnabled: boolean;
  supplierCacheHours: number | null;
}

@Injectable({ providedIn: 'root' })
export class SettingsApi {
  private readonly http = inject(HttpClient);

  get(): Observable<SettingsView> {
    return this.http.get<SettingsView>(`${API_BASE}/settings`);
  }

  save(body: SettingsBody): Observable<SettingsBody> {
    return this.http.put<SettingsBody>(`${API_BASE}/settings`, body);
  }
}
