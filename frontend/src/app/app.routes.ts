import { Routes } from '@angular/router';
import { authGuard } from './core/auth/guards/auth.guard';
import { platformGuard, tenantGuard } from './core/auth/guards/platform.guard';
import { AUTH_ROUTES } from './features/auth/auth.routes';

export const routes: Routes = [
  { path: '', pathMatch: 'full', redirectTo: 'app' },
  ...AUTH_ROUTES,
  {
    path: 'app',
    canActivate: [authGuard, tenantGuard],
    loadComponent: () => import('./core/layout/app-layout/app-layout').then((m) => m.AppLayout),
    children: [
      {
        path: '',
        pathMatch: 'full',
        title: 'Dashboard · EAS ERP',
        data: { breadcrumb: 'Dashboard' },
        loadComponent: () => import('./features/dashboard/pages/tenant-home/tenant-home').then((m) => m.TenantHomePage),
      },
      // Property features (plazas & shops) are parked since 2026-11-28; they return behind the PROPERTY module switch (ERP module 02).
      {
        path: 'account',
        data: { breadcrumb: 'My account' },
        loadChildren: () => import('./features/account/account.routes').then((m) => m.ACCOUNT_ROUTES),
      },
      {
        path: 'settings',
        data: { breadcrumb: 'Settings' },
        loadChildren: () => import('./features/settings/settings.routes').then((m) => m.SETTINGS_ROUTES),
      },
    ],
  },
  {
    path: 'platform',
    canActivate: [authGuard, platformGuard],
    loadComponent: () => import('./core/layout/platform-layout/platform-layout').then((m) => m.PlatformLayout),
    data: { breadcrumb: 'Platform' },
    loadChildren: () => import('./features/platform/platform.routes').then((m) => m.PLATFORM_ROUTES),
  },
  { path: '**', redirectTo: 'app' },
];
