import { Routes } from '@angular/router';
import { permissionGuard } from '../../core/permissions/permission.guard';
import { Permissions } from '../../core/permissions/permissions';

/** /app/purchasing (Purchases.View, checked by the parent route). Module 08: purchases into stock and what is owed to vendors. */
export const PURCHASING_ROUTES: Routes = [
  { path: '', pathMatch: 'full', redirectTo: 'purchases' },
  {
    path: 'purchases',
    data: { breadcrumb: 'Purchases' },
    children: [
      { path: '', title: 'Purchases · EAS ERP', loadComponent: () => import('./pages/purchases-list/purchases-list').then((m) => m.PurchasesListPage) },
      {
        path: 'new',
        data: { breadcrumb: 'New purchase' },
        title: 'New purchase · EAS ERP',
        canActivate: [permissionGuard(Permissions.Purchases.Manage)],
        loadComponent: () => import('./pages/purchase-form/purchase-form').then((m) => m.PurchaseFormPage),
      },
      {
        path: ':id/edit',
        data: { breadcrumb: 'Edit purchase' },
        title: 'Edit purchase · EAS ERP',
        canActivate: [permissionGuard(Permissions.Purchases.Manage)],
        loadComponent: () => import('./pages/purchase-form/purchase-form').then((m) => m.PurchaseFormPage),
      },
      {
        path: ':id',
        data: { breadcrumb: 'Purchase' },
        title: 'Purchase · EAS ERP',
        loadComponent: () => import('./pages/purchase-detail/purchase-detail').then((m) => m.PurchaseDetailPage),
      },
    ],
  },
  {
    path: 'payables',
    data: { breadcrumb: 'Payables' },
    title: 'Payables · EAS ERP',
    loadComponent: () => import('./pages/payables/payables').then((m) => m.PayablesPage),
  },
];
