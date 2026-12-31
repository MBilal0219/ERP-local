import { DestroyRef, inject, signal, untracked, WritableSignal } from '@angular/core';
import { NavigationStart, Router } from '@angular/router';

/** True while the browser's back or forward button is the cause of the navigation. */
let back = false;
let tracking = false;
const saved = new Map<string, unknown>();

/** Called once by the shell: notes whether each navigation came from back / forward. */
export function trackBackNavigation(router: Router): void {
  if (tracking) return;
  tracking = true;
  router.events.subscribe((e) => {
    if (e instanceof NavigationStart) back = e.navigationTrigger === 'popstate';
  });
}

export const cameBack = () => back;

/**
 * A page's own state (a filter, a search box, a grid page) that comes back when the user returns with the back
 * button, like the browser does on normal sites. Any other way in starts from `initial`. Memory only.
 * Call in an injection context: `protected readonly status = remembered('status', null as SaleStatus | null);`
 */
// shortcut: keyed by URL + name, so two grids on one page share their state; add a grid id if a page ever has two lists.
export function remembered<T>(name: string, initial: T): WritableSignal<T> {
  const router = inject(Router);
  const url = (untracked(router.currentNavigation)?.finalUrl ?? router.parseUrl(router.url)).toString().split('?')[0];
  const key = `${url}#${name}`;
  const state = signal<T>(back && saved.has(key) ? (saved.get(key) as T) : initial);
  inject(DestroyRef).onDestroy(() => saved.set(key, state()));
  return state;
}
