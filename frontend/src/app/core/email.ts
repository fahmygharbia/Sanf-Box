import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';

import { API_BASE } from './config';

export type EmailKind = 'smtp' | 'token';

export interface EmailProvider {
  id: string;
  kind: EmailKind;
  name: string;
  host: string | null;
  port: number | null;
  userName: string | null;
  fromAddress: string;
  hasSecret: boolean;
  maskedTail: string | null;
  isActive: boolean;
  updatedAt: string;
}

export interface EmailProviderDraft {
  kind: EmailKind;
  name: string;
  host?: string | null;
  port?: number | null;
  userName?: string | null;
  secret?: string | null;
  fromAddress: string;
  isActive?: boolean;
}

@Injectable({ providedIn: 'root' })
export class EmailApi {
  private readonly http = inject(HttpClient);

  providers(): Observable<EmailProvider[]> {
    return this.http.get<EmailProvider[]>(`${API_BASE}/email/providers`);
  }

  /** The newest email that actually left the system, or null while none has. */
  lastSent(): Observable<{ recipient: string; subject: string; sentAt: string } | null> {
    return this.http.get<{ recipient: string; subject: string; sentAt: string } | null>(`${API_BASE}/email/last-sent`);
  }

  save(draft: EmailProviderDraft): Observable<{ id: string; name: string; isActive: boolean; maskedTail: string | null }> {
    return this.http.put<{ id: string; name: string; isActive: boolean; maskedTail: string | null }>(
      `${API_BASE}/email/providers`,
      draft,
    );
  }
}
