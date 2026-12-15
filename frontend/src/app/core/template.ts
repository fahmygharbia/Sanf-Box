import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';

import { API_BASE } from './config';

export interface ResetTemplate {
  subject: string;
  body: string;
  buttonLabel: string;
  placeholders: string[];
}

@Injectable({ providedIn: 'root' })
export class TemplateApi {
  private readonly http = inject(HttpClient);

  get(): Observable<ResetTemplate> {
    return this.http.get<ResetTemplate>(`${API_BASE}/email/template`);
  }

  save(template: { subject: string; body: string; buttonLabel: string }): Observable<{ subject: string; buttonLabel: string }> {
    return this.http.put<{ subject: string; buttonLabel: string }>(`${API_BASE}/email/template`, template);
  }
}
