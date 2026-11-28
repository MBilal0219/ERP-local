import { ChangeDetectionStrategy, Component, effect, inject } from '@angular/core';
import { Router, RouterOutlet } from '@angular/router';
import { HlmToasterImports } from '@spartan-ng/helm/sonner';
import { AuthStore } from './core/auth/data-access/auth.store';
import { hideSplashAfterFirstNavigation } from './core/layout/splash';
import { ThemeService } from './core/theme/theme.service';

@Component({
  selector: 'app-root',
  imports: [RouterOutlet, HlmToasterImports],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <router-outlet />
    <hlm-toaster [theme]="theme.isDark() ? 'dark' : 'light'" position="top-center" richColors />
  `,
})
export class App {
  protected readonly theme = inject(ThemeService);

  constructor() {
    const store = inject(AuthStore);
    const router = inject(Router);
    hideSplashAfterFirstNavigation();
    // Logged out in another tab → leave protected pages here too.
    effect(() => {
      if (store.remoteLogout() > 0) void router.navigate(['/login']);
    });
  }
}
