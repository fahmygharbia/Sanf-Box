import { HttpClient } from '@angular/common/http';
import { Injectable, computed, inject, signal } from '@angular/core';
import { Router } from '@angular/router';
import { Observable, tap } from 'rxjs';

import { API_BASE } from './config';

export type Role = 'Owner' | 'Admin' | 'User';

export interface Me {
  email: string | null;
  role: Role | null;
  allowance?: number;
  used?: number;
  remaining?: number;
}

/** Who is signed in, and the one place that knows it. */
@Injectable({ providedIn: 'root' })
export class Auth {
  private readonly http = inject(HttpClient);
  private readonly router = inject(Router);

  readonly me = signal<Me | null>(null);
  readonly signedIn = computed(() => this.me()?.email != null);
  readonly isAdmin = computed(() => this.me()?.role === 'Owner' || this.me()?.role === 'Admin');

  load(): void {
    this.meRequest().subscribe({
      next: (me) => this.me.set(me),
      error: () => this.me.set(null),
    });
  }

  /** The one request that answers "who is this". The guard waits on it instead of guessing. */
  meRequest(): Observable<Me> {
    return this.http.get<Me>(`${API_BASE}/auth/me`);
  }

  signIn(email: string, password: string): Observable<Me> {
    return this.http
      .post<Me>(`${API_BASE}/auth/sign-in`, { email, password })
      .pipe(tap((me) => this.me.set(me)));
  }

  signOut(): void {
    this.http.post(`${API_BASE}/auth/sign-out`, {}).subscribe({
      next: () => {
        this.me.set(null);
        void this.router.navigateByUrl('/login');
      },
      error: () => {
        this.me.set(null);
        void this.router.navigateByUrl('/login');
      },
    });
  }
}
