import { Routes } from '@angular/router';
import { permissionGuard } from '../../core/permissions/permission.guard';
import { Permissions } from '../../core/permissions/permissions';

const manage = [permissionGuard(Permissions.Plazas.Manage)];

/** /app/plazas/* — plazas and their shops / units (M04). Forms are routed pages. */
export const PLAZAS_ROUTES: Routes = [
  {
    path: '',
    pathMatch: 'full',
    title: 'Plazas · EAS Property ERP',
    loadComponent: () => import('./pages/plazas-list/plazas-list').then((m) => m.PlazasListPage),
  },
  {
    path: 'new',
    canActivate: manage,
    data: { breadcrumb: 'New plaza' },
    title: 'New plaza · EAS Property ERP',
    loadComponent: () => import('./pages/plaza-form/plaza-form').then((m) => m.PlazaFormPage),
  },
  {
    path: ':id',
    data: { breadcrumb: 'Plaza' },
    children: [
      {
        path: '',
        title: 'Plaza · EAS Property ERP',
        loadComponent: () => import('./pages/plaza-detail/plaza-detail').then((m) => m.PlazaDetailPage),
      },
      {
        path: 'edit',
        canActivate: manage,
        data: { breadcrumb: 'Edit' },
        title: 'Edit plaza · EAS Property ERP',
        loadComponent: () => import('./pages/plaza-form/plaza-form').then((m) => m.PlazaFormPage),
      },
      {
        path: 'shops/new',
        canActivate: manage,
        data: { breadcrumb: 'New shop' },
        title: 'New shop · EAS Property ERP',
        loadComponent: () => import('./pages/unit-form/unit-form').then((m) => m.UnitFormPage),
      },
      {
        path: 'shops/:unitId',
        canActivate: manage,
        data: { breadcrumb: 'Edit shop' },
        title: 'Edit shop · EAS Property ERP',
        loadComponent: () => import('./pages/unit-form/unit-form').then((m) => m.UnitFormPage),
      },
    ],
  },
];
