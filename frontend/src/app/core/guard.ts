import { inject } from '@angular/core';
import { CanActivateFn, Router } from '@angular/router';
import { HttpClient } from '@angular/common/http';
import { catchError, map, of } from 'rxjs';

import { API_BASE } from './config';
import { Auth, Me } from './auth';

/** Nobody reaches a page without a session: the API decides, this only follows its answer. */
export const signedIn: CanActivateFn = () => {
  const auth = inject(Auth);
  const http = inject(HttpClient);
  const router = inject(Router);

  if (auth.signedIn()) {
    return true;
  }

  return http.get<Me>(`${API_BASE}/auth/me`).pipe(
    map((me) => {
      auth.me.set(me);
      return true;
    }),
    catchError(() => {
      auth.me.set(null);
      void router.navigateByUrl('/login');
      return of(false);
    }),
  );
};

/** The admin pages answer to the same rule the API enforces; this only stops a pointless screen. */
export const adminOnly: CanActivateFn = () => {
  const auth = inject(Auth);
  const router = inject(Router);

  if (auth.isAdmin()) {
    return true;
  }

  void router.navigateByUrl('/');
  return false;
};
