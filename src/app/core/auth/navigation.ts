/** Only same-app relative paths are accepted as a post-login return URL (no open redirects). */
export function safeReturnUrl(url: string | null | undefined): string | null {
  return url && url.startsWith('/') && !url.startsWith('//') && !url.startsWith('/\\') ? url : null;
}

/** Where to go after sign-in: the requested page, else the home of the session type. */
export function landingUrl(isPlatform: boolean, returnUrl?: string | null): string {
  const home = isPlatform ? '/platform' : '/app';
  const safe = safeReturnUrl(returnUrl);
  if (!safe) return home;
  // never bounce a platform session into a tenant page or vice versa
  return safe.startsWith('/platform') === isPlatform ? safe : home;
}
