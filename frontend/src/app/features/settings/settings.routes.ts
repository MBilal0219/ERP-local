import { Routes } from '@angular/router';
import { permissionGuard } from '../../core/permissions/permission.guard';
import { Permissions } from '../../core/permissions/permissions';

/** /app/settings/* — every route is permission-guarded for UX; the API re-checks every call. Forms are routed pages (no drawers). */
export const SETTINGS_ROUTES: Routes = [
  { path: '', pathMatch: 'full', redirectTo: 'users' },
  {
    path: 'users',
    canActivate: [permissionGuard(Permissions.Users.View)],
    data: { breadcrumb: 'Users' },
    children: [
      {
        path: '',
        title: 'Users · EAS ERP',
        loadComponent: () => import('./pages/users-list/users-list').then((m) => m.UsersListPage),
      },
      {
        path: 'invite',
        canActivate: [permissionGuard(Permissions.Users.Manage)],
        data: { breadcrumb: 'Add user' },
        title: 'Add user · EAS ERP',
        loadComponent: () => import('./pages/user-invite/user-invite').then((m) => m.UserInvitePage),
      },
      {
        path: ':id',
        canActivate: [permissionGuard(Permissions.Users.Manage)],
        data: { breadcrumb: 'Edit user' },
        title: 'Edit user · EAS ERP',
        loadComponent: () => import('./pages/user-edit/user-edit').then((m) => m.UserEditPage),
      },
    ],
  },
  {
    path: 'roles',
    canActivate: [permissionGuard(Permissions.Roles.View)],
    data: { breadcrumb: 'Roles' },
    children: [
      {
        path: '',
        title: 'Roles · EAS ERP',
        loadComponent: () => import('./pages/roles-list/roles-list').then((m) => m.RolesListPage),
      },
      {
        path: ':id',
        data: { breadcrumb: 'Role' },
        title: 'Role · EAS ERP',
        loadComponent: () => import('./pages/role-editor/role-editor').then((m) => m.RoleEditorPage),
      },
    ],
  },
  {
    path: 'branches',
    canActivate: [permissionGuard(Permissions.Branches.View)],
    data: { breadcrumb: 'Branches' },
    loadChildren: () => import('../company/branches/branches.routes').then((m) => m.BRANCHES_ROUTES),
  },
  {
    path: 'numbering',
    canActivate: [permissionGuard(Permissions.Settings.Manage)],
    data: { breadcrumb: 'Series setup' },
    loadChildren: () => import('../company/series/series.routes').then((m) => m.SERIES_ROUTES),
  },
  {
    path: 'print',
    canActivate: [permissionGuard(Permissions.Settings.Manage)],
    data: { breadcrumb: 'Print settings' },
    children: [
      {
        path: '',
        title: 'Print settings · EAS ERP',
        loadComponent: () => import('../company/print-settings/print-settings').then((m) => m.PrintSettingsPage),
      },
      {
        path: 'templates/:id',
        data: { breadcrumb: 'Print template' },
        title: 'Print template · EAS ERP',
        loadComponent: () => import('../company/print-settings/template-designer/template-designer').then((m) => m.TemplateDesignerPage),
      },
    ],
  },
  {
    path: 'audit',
    canActivate: [permissionGuard(Permissions.Audit.View)],
    data: { breadcrumb: 'Audit log' },
    title: 'Audit log · EAS ERP',
    loadComponent: () => import('./pages/audit-log/audit-log').then((m) => m.AuditLogPage),
  },
  {
    path: 'sidebar',
    canActivate: [permissionGuard(Permissions.Menu.Design)],
    data: { breadcrumb: 'Sidebar design' },
    title: 'Sidebar design · EAS ERP',
    loadComponent: () => import('../menu-design/pages/menu-designer/menu-designer').then((m) => m.MenuDesignerPage),
  },
];
