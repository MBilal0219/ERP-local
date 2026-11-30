import { Routes } from '@angular/router';
import { permissionGuard } from '../../../core/permissions/permission.guard';
import { Permissions } from '../../../core/permissions/permissions';

/** /app/settings/branches/* */
export const BRANCHES_ROUTES: Routes = [
  {
    path: '',
    title: 'Branches · EAS ERP',
    loadComponent: () => import('./pages/branches-list/branches-list').then((m) => m.BranchesListPage),
  },
  {
    path: 'new',
    canActivate: [permissionGuard(Permissions.Branches.Manage)],
    data: { breadcrumb: 'New branch' },
    title: 'New branch · EAS ERP',
    loadComponent: () => import('./pages/branch-form/branch-form').then((m) => m.BranchFormPage),
  },
  {
    path: ':id',
    canActivate: [permissionGuard(Permissions.Branches.Manage)],
    data: { breadcrumb: 'Branch' },
    title: 'Branch · EAS ERP',
    loadComponent: () => import('./pages/branch-form/branch-form').then((m) => m.BranchFormPage),
  },
];
