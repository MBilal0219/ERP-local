import { Routes } from '@angular/router';
import { permissionGuard } from '../../core/permissions/permission.guard';
import { Permissions } from '../../core/permissions/permissions';
import { SaleKind } from './data-access/sales.api';

/** List, new, edit and detail of one kind; the pages read `saleKind` from the route data. */
function kindRoutes(path: string, saleKind: SaleKind, title: string, noun: string, crumb: string): Routes {
  const data = { saleKind };
  return [{
    path,
    data: { breadcrumb: title, ...data },
    children: [
      { path: '', title: `${title} · EAS ERP`, data, loadComponent: () => import('./pages/sales-list/sales-list').then((m) => m.SalesListPage) },
      {
        path: 'new', data: { breadcrumb: `New ${noun}`, ...data }, title: `New ${noun} · EAS ERP`, canActivate: [permissionGuard(Permissions.Sales.Manage)],
        loadComponent: () => import('./pages/sale-form/sale-form').then((m) => m.SaleFormPage),
      },
      {
        path: ':id/edit', data: { breadcrumb: `Edit ${noun}`, ...data }, title: `Edit ${noun} · EAS ERP`, canActivate: [permissionGuard(Permissions.Sales.Manage)],
        loadComponent: () => import('./pages/sale-form/sale-form').then((m) => m.SaleFormPage),
      },
      {
        path: ':id', data: { breadcrumb: crumb, ...data }, title: `${crumb} · EAS ERP`,
        loadComponent: () => import('./pages/sale-detail/sale-detail').then((m) => m.SaleDetailPage),
      },
    ],
  }];
}

/** /app/sales (Sales.View, checked by the parent route). Module 10: invoices out of stock, goods back, and what customers owe. */
export const SALES_ROUTES: Routes = [
  { path: '', pathMatch: 'full', redirectTo: 'invoices' },
  ...kindRoutes('invoices', 'Invoice', 'Sales invoices', 'sale', 'Invoice'),
  ...kindRoutes('returns', 'Return', 'Sales returns', 'sales return', 'Return'),
  {
    path: 'pos',
    data: { breadcrumb: 'Point of sale' },
    title: 'Point of sale · EAS ERP',
    canActivate: [permissionGuard(Permissions.Sales.Manage)],
    loadComponent: () => import('./pages/pos/pos').then((m) => m.PosPage),
  },
  {
    path: 'receivables',
    data: { breadcrumb: 'Receivables' },
    title: 'Receivables · EAS ERP',
    loadComponent: () => import('./pages/receivables/receivables').then((m) => m.ReceivablesPage),
  },
  {
    path: 'price-policy',
    data: { breadcrumb: 'Price policy' },
    title: 'Price policy · EAS ERP',
    loadComponent: () => import('./pages/price-policy/price-policy').then((m) => m.PricePolicyPage),
  },
  {
    path: 'settings',
    data: { breadcrumb: 'Sales rules' },
    title: 'Sales rules · EAS ERP',
    loadComponent: () => import('./pages/sales-settings/sales-settings').then((m) => m.SalesSettingsPage),
  },
];
