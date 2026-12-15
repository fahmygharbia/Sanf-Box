import { inject } from '@angular/core';
import { CanActivateFn, Router } from '@angular/router';
import { Observable, catchError, map, of, shareReplay } from 'rxjs';

import { Auth, Me } from './auth';

/**
 * The session answer, asked once. A guard that decides before /api/auth/me has answered sends a signed-in
 * person away from the page they typed; waiting for the answer is the difference between a working deep
 * link and a bounce.
 */
let pending: Observable<Me | null> | null = null;

const session = (auth: Auth): Observable<Me | null> => {
  if (auth.me()) {
    return of(auth.me());
  }

  pending ??= auth.meRequest().pipe(
    map((me) => {
      auth.me.set(me);
      return me;
    }),
    catchError(() => {
      auth.me.set(null);
      return of(null);
    }),
    shareReplay(1),
  );

  return pending;
};

/** Nobody reaches a page without a session: the API decides, this only follows its answer. */
export const signedIn: CanActivateFn = () => {
  const auth = inject(Auth);
  const router = inject(Router);

  return session(auth).pipe(
    map((me) => {
      if (me) {
        return true;
      }

      void router.navigateByUrl('/login');
      return false;
    }),
  );
};

/** The admin pages answer to the same rule the API enforces; this only stops a pointless screen. */
export const adminOnly: CanActivateFn = () => {
  const auth = inject(Auth);
  const router = inject(Router);

  return session(auth).pipe(
    map((me) => {
      const admin = me?.role === 'Owner' || me?.role === 'Admin';
      if (!admin) {
        void router.navigateByUrl('/');
        return false;
      }

      return true;
    }),
  );
};
