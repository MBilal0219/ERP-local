/** Only same-app relative paths are accepted as a post-login return URL (no open redirects). */
export function safeReturnUrl(url: string | null | undefined): string | null {
  return url && url.startsWith('/') && !url.startsWith('//') && !url.startsWith('/\\') ? url : null;
}

/**
 * Where to go after sign-in: the dashboard of the session type, unless a return URL points at a page inside that
 * same area. Anything else (sign-in screens, the other area, the bare root) lands on the dashboard.
 */
export function landingUrl(isPlatform: boolean, returnUrl?: string | null): string {
  const home = isPlatform ? '/platform' : '/app';
  const safe = safeReturnUrl(returnUrl);
  if (!safe) return home;
  const path = safe.split(/[?#]/)[0];
  return path === home || path.startsWith(home + '/') ? safe : home;
}
