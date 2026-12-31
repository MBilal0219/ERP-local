import { provideHttpClient, withFetch, withInterceptors } from '@angular/common/http';
import { ApplicationConfig, provideBrowserGlobalErrorListeners } from '@angular/core';
import { PreloadAllModules, provideRouter, withComponentInputBinding, withPreloading, withViewTransitions } from '@angular/router';
import { provideHlmCardConfig } from '@spartan-ng/helm/card';
import { provideHlmItemConfig } from '@spartan-ng/helm/item';
// The token file only: the sidebar's index would pull the whole sidebar, its tooltips and icons into the first load.
import { provideHlmSidebarConfig } from './ui/sidebar/src/lib/hlm-sidebar.token';
import { routes } from './app.routes';
import { provideAuthInitializer } from './core/auth/app-init';
import { branchInterceptor } from './core/company/branch.interceptor';
import { authInterceptor } from './core/auth/interceptors/auth.interceptor';
import { errorToastInterceptor } from './core/http/error-toast.interceptor';
import { httpCacheInterceptor } from './core/http/http-cache';
import { provideLive } from './core/live/provide-live';

export const appConfig: ApplicationConfig = {
  providers: [
    provideBrowserGlobalErrorListeners(),
    // Every page's code loads in the background after the first one, so a click opens a page at once (Next.js's
    // link prefetch); a page change cross-fades (the browser's view transition, off for reduced motion in styles).
    provideRouter(routes, withComponentInputBinding(), withPreloading(PreloadAllModules), withViewTransitions()),
    provideHttpClient(withFetch(), withInterceptors([httpCacheInterceptor, errorToastInterceptor, authInterceptor, branchInterceptor])),
    provideAuthInitializer(),
    provideLive(),   // real-time updates follow the tenant session (ERP module 01 §3)
    // Sidebar always starts open; a collapse lasts only for the current page load (max-age 0 = not remembered).
    // New cookie name so an older remembered "collapsed" state is ignored.
    provideHlmSidebarConfig({ defaultOpen: true, sidebarCookieName: 'eas_sidebar', sidebarCookieMaxAge: 0 }),
    // Compact ERP density, set once through spartan's own config: every card and item uses the small spacing.
    provideHlmCardConfig({ size: 'sm' }),
    provideHlmItemConfig({ size: 'sm' }),
  ],
};
