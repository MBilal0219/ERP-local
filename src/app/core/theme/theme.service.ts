import { computed, DOCUMENT, effect, inject, Injectable, signal } from '@angular/core';

export type ThemeMode = 'light' | 'dark' | 'system';

const STORAGE_KEY = 'theme';

/**
 * Light / dark / system (M00 §5). Toggles the `dark` class on <html>; public/theme-init.js applies the
 * saved choice before Angular boots. localStorage holds only this UI preference (never auth data).
 */
@Injectable({ providedIn: 'root' })
export class ThemeService {
  private readonly document = inject(DOCUMENT);
  private readonly media = this.document.defaultView?.matchMedia('(prefers-color-scheme: dark)');
  private readonly systemDark = signal(this.media?.matches ?? false);

  readonly mode = signal<ThemeMode>(this.read());
  readonly isDark = computed(() => this.mode() === 'dark' || (this.mode() === 'system' && this.systemDark()));

  constructor() {
    this.media?.addEventListener('change', (e) => this.systemDark.set(e.matches));
    effect(() => {
      this.document.documentElement.classList.toggle('dark', this.isDark());
      try {
        localStorage.setItem(STORAGE_KEY, this.mode());
      } catch {
        /* storage blocked */
      }
    });
  }

  set(mode: ThemeMode): void {
    this.mode.set(mode);
  }

  private read(): ThemeMode {
    try {
      const saved = localStorage.getItem(STORAGE_KEY);
      return saved === 'light' || saved === 'dark' || saved === 'system' ? saved : 'system';
    } catch {
      return 'system';
    }
  }
}
