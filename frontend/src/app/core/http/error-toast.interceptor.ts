import { HttpContext, HttpContextToken, HttpErrorResponse, HttpInterceptorFn } from '@angular/common/http';
import { toast } from '@spartan-ng/brain/sonner';
import { catchError, throwError } from 'rxjs';
import { problemMessage } from './problem';

/** Set on a request whose failure the page explains itself (a conflict dialog, a silent background check). */
export const QUIET_ERRORS = new HttpContextToken<boolean>(() => false);

/** `http.post(url, body, quietErrors())` — no automatic error toast for this request. */
export const quietErrors = () => ({ context: new HttpContext().set(QUIET_ERRORS, true) });

const CHANGES = new Set(['POST', 'PUT', 'PATCH', 'DELETE']);
/** Sign-in screens show their own messages; a failed token refresh is not the user's action. */
const SKIP = /^\/api\/(auth\/|hubs\/)/;

/**
 * Every failed action shows a toast with the server's reason (owner 2026-12-18: "jo bhi kaam ho … error aye … sb pr"):
 * any change request that fails, and a read that fails because the server is down, unreachable or refuses access.
 * 401 is left to the auth interceptor (refresh or sign-in). Same message twice = one toast (sonner id).
 */
export const errorToastInterceptor: HttpInterceptorFn = (req, next) => {
  if (!req.url.startsWith('/api/') || SKIP.test(req.url) || req.context.get(QUIET_ERRORS)) return next(req);
  return next(req).pipe(
    catchError((error: unknown) => {
      if (error instanceof HttpErrorResponse && shouldToast(req.method, error.status)) {
        shown.add(error);
        showError(error);
      }
      return throwError(() => error);
    }),
  );
};

export function shouldToast(method: string, status: number): boolean {
  if (status === 401) return false;
  if (CHANGES.has(method.toUpperCase())) return status === 0 || status >= 400;
  return status === 0 || status === 403 || status >= 500;
}

/** Errors the interceptor already toasted, so a page's own catch does not toast them twice. */
const shown = new WeakSet<object>();

function showError(error: unknown): void {
  const message = problemMessage(error);
  toast.error(message, { id: `http:${message}` });   // same message twice = one toast
}

/**
 * For a page's catch block: toast the API's reason unless the HTTP layer already did (every failed save is toasted
 * there). Use it instead of `toast.error(problemMessage(error))`.
 */
export function toastError(error: unknown): void {
  if (typeof error === 'object' && error !== null && shown.has(error)) return;
  showError(error);
}
