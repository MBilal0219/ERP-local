import { HttpContextToken, HttpErrorResponse, HttpInterceptorFn, HttpRequest } from '@angular/common/http';
import { inject } from '@angular/core';
import { Router } from '@angular/router';
import { catchError, from, switchMap, throwError } from 'rxjs';
import { problemCode } from '../../http/problem';
import { AuthStore } from '../data-access/auth.store';

const RETRIED = new HttpContextToken<boolean>(() => false);
const LOCKOUT_CODES = new Set(['tenant_suspended', 'membership_inactive']);
/** Endpoints where a 401 is a real answer, not an expired access token. */
const NO_REFRESH = /^\/api\/auth\/(login|refresh|select-tenant|forgot-password|reset-password|invite|password\/first-change)/;

/**
 * - Attaches the in-memory access token as `Authorization: Bearer` to /api calls.
 * - Sends cookies (withCredentials) only to /api/auth/* (the refresh cookie is scoped there anyway).
 * - On 401: one shared refresh (RefreshCoordinator) → retry the request once; otherwise sign out.
 */
export const authInterceptor: HttpInterceptorFn = (req, next) => {
  if (!req.url.startsWith('/api/')) return next(req);

  const store = inject(AuthStore);
  const router = inject(Router);
  const explicitAuth = req.headers.has('Authorization');   // e.g. pre-auth token on select-tenant

  const withAuth = (request: HttpRequest<unknown>) => {
    let r = request.url.startsWith('/api/auth/') ? request.clone({ withCredentials: true }) : request;
    const token = store.accessToken();
    if (token && !explicitAuth) r = r.clone({ setHeaders: { Authorization: `Bearer ${token}` } });
    return r;
  };

  return next(withAuth(req)).pipe(
    catchError((error: unknown) => {
      // Suspended tenant / deactivated membership: the session is over for good — no refresh can fix it.
      const lockout = error instanceof HttpErrorResponse && error.status === 403 ? problemCode(error) : null;
      if (lockout && LOCKOUT_CODES.has(lockout) && store.isAuthenticated()) {
        store.clear();
        void router.navigate(['/login'], { queryParams: { reason: lockout } });
        return throwError(() => error);
      }

      const canRefresh =
        error instanceof HttpErrorResponse &&
        error.status === 401 &&
        !explicitAuth &&
        !NO_REFRESH.test(req.url) &&
        !req.context.get(RETRIED);
      if (!canRefresh) return throwError(() => error);

      const wasSignedIn = store.isAuthenticated();
      return from(store.refresh()).pipe(
        switchMap((ok) => {
          if (!ok) {
            store.clear();
            if (wasSignedIn) void router.navigate(['/login'], { queryParams: { returnUrl: router.url } });
            return throwError(() => error);
          }
          return next(withAuth(req.clone({ context: req.context.set(RETRIED, true) })));
        }),
      );
    }),
  );
};
