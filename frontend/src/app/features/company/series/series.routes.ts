import { Routes } from '@angular/router';

/** /app/settings/numbering (Settings.Manage, checked by the parent route): one page, form left and series right (eas-accounts' Series Setup). */
export const SERIES_ROUTES: Routes = [
  {
    path: '',
    title: 'Series setup · EAS ERP',
    loadComponent: () => import('./pages/series-setup/series-setup').then((m) => m.SeriesSetupPage),
  },
  {
    path: ':id',
    data: { breadcrumb: 'Series' },
    title: 'Series setup · EAS ERP',
    loadComponent: () => import('./pages/series-setup/series-setup').then((m) => m.SeriesSetupPage),
  },
];
