import { DOCUMENT, inject, Injectable, signal } from '@angular/core';

export type TextDirection = 'ltr' | 'rtl';

const STORAGE_KEY = 'dir';

/**
 * RTL support — prepared, NOT exposed in the UI yet (planned for an Urdu locale).
 * Sets `dir` (and optionally `lang`) on <html>; public/theme-init.js restores it before boot.
 * Components must use logical Tailwind utilities (ms-/me-, ps-/pe-, start-/end-, text-start/end)
 * so switching direction needs no restyling. Changing direction reloads the page so Angular CDK
 * overlays (menus, dialogs) pick up the new Directionality.
 */
@Injectable({ providedIn: 'root' })
export class DirectionService {
  private readonly document = inject(DOCUMENT);
  readonly dir = signal<TextDirection>(this.document.documentElement.getAttribute('dir') === 'rtl' ? 'rtl' : 'ltr');

  set(dir: TextDirection, lang?: string): void {
    if (dir === this.dir()) return;
    try {
      localStorage.setItem(STORAGE_KEY, dir);
    } catch {
      /* storage blocked */
    }
    const root = this.document.documentElement;
    root.setAttribute('dir', dir);
    if (lang) root.setAttribute('lang', lang);
    this.document.defaultView?.location.reload();
  }
}
