import { DOCUMENT, inject } from '@angular/core';
import { NavigationCancel, NavigationCancellationCode, NavigationEnd, NavigationError, Router } from '@angular/router';
import { filter, take } from 'rxjs';

/**
 * Removes the full-page loader of index.html (#app-splash) once the first navigation has finished — i.e. after the
 * session restore, the guards and the lazy route chunk — so a reload never shows a blank page. A guard redirect
 * keeps it up until the redirected page is ready. Call from an injection context (App constructor).
 */
export function hideSplashAfterFirstNavigation(): void {
  const document = inject(DOCUMENT);
  inject(Router)
    .events.pipe(
      filter(
        (e) =>
          e instanceof NavigationEnd ||
          e instanceof NavigationError ||
          (e instanceof NavigationCancel && e.code !== NavigationCancellationCode.Redirect && e.code !== NavigationCancellationCode.SupersededByNewNavigation),
      ),
      take(1),
    )
    .subscribe(() => {
      const splash = document.getElementById('app-splash');
      if (!splash) return;
      splash.classList.add('app-splash-out');
      setTimeout(() => {
        (document.defaultView as (Window & { easSplash?: { destroy(): void } }) | null)?.easSplash?.destroy();
        splash.remove();
      }, 250);
    });
}
