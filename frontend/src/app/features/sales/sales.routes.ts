import { Routes } from '@angular/router';
import { permissionGuard } from '../../core/permissions/permission.guard';
import { Permissions } from '../../core/permissions/permissions';

/** /app/sales (Sales.View, checked by the parent route). Module 10: invoices out of stock and what customers owe. */
export const SALES_ROUTES: Routes = [
  { path: '', pathMatch: 'full', redirectTo: 'invoices' },
  {
    path: 'invoices',
    data: { breadcrumb: 'Sales invoices' },
    children: [
      { path: '', title: 'Sales invoices · EAS ERP', loadComponent: () => import('./pages/sales-list/sales-list').then((m) => m.SalesListPage) },
      {
        path: 'new',
        data: { breadcrumb: 'New sale' },
        title: 'New sale · EAS ERP',
        canActivate: [permissionGuard(Permissions.Sales.Manage)],
        loadComponent: () => import('./pages/sale-form/sale-form').then((m) => m.SaleFormPage),
      },
      {
        path: ':id/edit',
        data: { breadcrumb: 'Edit sale' },
        title: 'Edit sale · EAS ERP',
        canActivate: [permissionGuard(Permissions.Sales.Manage)],
        loadComponent: () => import('./pages/sale-form/sale-form').then((m) => m.SaleFormPage),
      },
      {
        path: ':id',
        data: { breadcrumb: 'Invoice' },
        title: 'Sale invoice · EAS ERP',
        loadComponent: () => import('./pages/sale-detail/sale-detail').then((m) => m.SaleDetailPage),
      },
    ],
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
