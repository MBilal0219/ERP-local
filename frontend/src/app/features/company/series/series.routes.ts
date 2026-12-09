import { Routes } from '@angular/router';

/** /app/settings/numbering/* (Settings.Manage, checked by the parent route). */
export const SERIES_ROUTES: Routes = [
  {
    path: '',
    title: 'Document numbering · EAS ERP',
    loadComponent: () => import('./pages/series-list/series-list').then((m) => m.SeriesListPage),
  },
  {
    path: 'new',
    data: { breadcrumb: 'New series' },
    title: 'New series · EAS ERP',
    loadComponent: () => import('./pages/series-form/series-form').then((m) => m.SeriesFormPage),
  },
  {
    path: ':id',
    data: { breadcrumb: 'Series' },
    title: 'Series · EAS ERP',
    loadComponent: () => import('./pages/series-form/series-form').then((m) => m.SeriesFormPage),
  },
];
