import { Routes } from '@angular/router';
import { permissionGuard } from '../../core/permissions/permission.guard';
import { Permissions } from '../../core/permissions/permissions';

/** /app/production (Production.View, checked by the parent route). Module 09: production orders from plan to finished goods. */
export const PRODUCTION_ROUTES: Routes = [
  { path: '', pathMatch: 'full', redirectTo: 'orders' },
  {
    path: 'orders',
    data: { breadcrumb: 'Production orders' },
    children: [
      { path: '', title: 'Production orders · EAS ERP', loadComponent: () => import('./pages/orders-list/orders-list').then((m) => m.ProductionOrdersPage) },
      {
        path: 'new',
        data: { breadcrumb: 'Start production' },
        title: 'Start production · EAS ERP',
        canActivate: [permissionGuard(Permissions.Production.Manage)],
        loadComponent: () => import('./pages/order-form/order-form').then((m) => m.ProductionOrderFormPage),
      },
      {
        path: ':id/edit',
        data: { breadcrumb: 'Change plan' },
        title: 'Change plan · EAS ERP',
        canActivate: [permissionGuard(Permissions.Production.Manage)],
        loadComponent: () => import('./pages/order-form/order-form').then((m) => m.ProductionOrderFormPage),
      },
      {
        path: ':id',
        data: { breadcrumb: 'Production order' },
        title: 'Production order · EAS ERP',
        loadComponent: () => import('./pages/order-detail/order-detail').then((m) => m.ProductionOrderPage),
      },
    ],
  },
];
