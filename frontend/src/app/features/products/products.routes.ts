import { Routes } from '@angular/router';

/** /app/products (Products.View, checked by the parent route). Module 05: units of measure; products and packings come with module 06. */
export const PRODUCTS_ROUTES: Routes = [
  { path: '', pathMatch: 'full', redirectTo: 'units' },
  {
    path: 'units',
    data: { breadcrumb: 'Units of measure' },
    children: [
      { path: '', title: 'Units of measure · EAS ERP', loadComponent: () => import('./pages/units-setup/units-setup').then((m) => m.UnitsSetupPage) },
      {
        path: ':id',
        data: { breadcrumb: 'Unit' },
        title: 'Units of measure · EAS ERP',
        loadComponent: () => import('./pages/units-setup/units-setup').then((m) => m.UnitsSetupPage),
      },
    ],
  },
];
