import { provideHttpClient, withFetch, withInterceptors } from '@angular/common/http';
import { ApplicationConfig, provideBrowserGlobalErrorListeners } from '@angular/core';
import { provideRouter, withComponentInputBinding } from '@angular/router';
import { provideHlmSidebarConfig } from '@spartan-ng/helm/sidebar';
import { routes } from './app.routes';
import { provideAuthInitializer } from './core/auth/app-init';
import { authInterceptor } from './core/auth/interceptors/auth.interceptor';

export const appConfig: ApplicationConfig = {
  providers: [
    provideBrowserGlobalErrorListeners(),
    provideRouter(routes, withComponentInputBinding()),
    provideHttpClient(withFetch(), withInterceptors([authInterceptor])),
    provideAuthInitializer(),
    // Sidebar always starts open; a collapse lasts only for the current page load (max-age 0 = not remembered).
    // New cookie name so an older remembered "collapsed" state is ignored.
    provideHlmSidebarConfig({ defaultOpen: true, sidebarCookieName: 'eas_sidebar', sidebarCookieMaxAge: 0 }),
  ],
};
