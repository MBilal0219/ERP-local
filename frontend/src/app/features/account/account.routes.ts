import { Routes } from '@angular/router';

/**
 * My account — the signed-in person's own settings, for every user (no permission needed: only their own data).
 * Mounted at /app/account (tenant sessions) and /platform/account (EAS staff).
 */
export const ACCOUNT_ROUTES: Routes = [
  {
    path: '',
    loadComponent: () => import('./components/account-layout/account-layout').then((m) => m.AccountLayout),
    children: [
      { path: '', pathMatch: 'full', redirectTo: 'sessions' },
      {
        path: 'sessions',
        title: 'Sessions · EAS ERP',
        data: { breadcrumb: 'Sessions' },
        loadComponent: () => import('./pages/sessions/sessions').then((m) => m.SessionsPage),
      },
    ],
  },
];
