import { Routes } from '@angular/router';

/** /platform/* — EAS super admins (platformGuard on the parent). Every form is a routed page (no drawers). */
export const PLATFORM_ROUTES: Routes = [
  {
    path: '',
    pathMatch: 'full',
    title: 'Dashboard · EAS Platform',
    data: { breadcrumb: 'Dashboard' },
    loadComponent: () => import('./pages/platform-home/platform-home').then((m) => m.PlatformHomePage),
  },
  {
    path: 'organizations',
    data: { breadcrumb: 'Organizations' },
    children: [
      {
        path: '',
        title: 'Organizations · EAS Platform',
        loadComponent: () => import('./pages/organizations-list/organizations-list').then((m) => m.OrganizationsListPage),
      },
      {
        path: 'new',
        data: { breadcrumb: 'New organization' },
        title: 'New organization · EAS Platform',
        loadComponent: () => import('./pages/organization-form/organization-form').then((m) => m.OrganizationFormPage),
      },
      {
        path: ':id',
        data: { breadcrumb: 'Organization' },
        children: [
          {
            path: '',
            title: 'Organization · EAS Platform',
            loadComponent: () => import('./pages/organization-detail/organization-detail').then((m) => m.OrganizationDetailPage),
          },
          {
            path: 'edit',
            data: { breadcrumb: 'Edit' },
            title: 'Edit organization · EAS Platform',
            loadComponent: () => import('./pages/organization-form/organization-form').then((m) => m.OrganizationFormPage),
          },
        ],
      },
    ],
  },
  {
    path: 'tenants',
    data: { breadcrumb: 'Tenants' },
    children: [
      {
        path: '',
        title: 'Tenants · EAS Platform',
        loadComponent: () => import('./pages/tenants-list/tenants-list').then((m) => m.TenantsListPage),
      },
      {
        path: 'new',
        data: { breadcrumb: 'New tenant' },
        title: 'New tenant · EAS Platform',
        loadComponent: () => import('./pages/tenant-form/tenant-form').then((m) => m.TenantFormPage),
      },
      {
        path: ':id',
        data: { breadcrumb: 'Tenant' },
        children: [
          {
            path: '',
            title: 'Tenant · EAS Platform',
            loadComponent: () => import('./pages/tenant-detail/tenant-detail').then((m) => m.TenantDetailPage),
          },
          {
            path: 'sidebar',
            data: { breadcrumb: 'Company sidebar', menuMode: 'platform' },
            title: 'Company sidebar · EAS Platform',
            loadComponent: () => import('../menu-design/pages/menu-designer/menu-designer').then((m) => m.MenuDesignerPage),
          },
          {
            path: 'edit',
            data: { breadcrumb: 'Edit' },
            title: 'Edit tenant · EAS Platform',
            loadComponent: () => import('./pages/tenant-form/tenant-form').then((m) => m.TenantFormPage),
          },
        ],
      },
    ],
  },
  {
    path: 'sidebar-templates',
    data: { breadcrumb: 'Sidebar templates' },
    children: [
      {
        path: '',
        title: 'Sidebar templates · EAS Platform',
        loadComponent: () => import('../menu-design/pages/menu-templates/menu-templates').then((m) => m.MenuTemplatesPage),
      },
      {
        path: ':id',
        data: { breadcrumb: 'Template', menuMode: 'template' },
        title: 'Sidebar template · EAS Platform',
        loadComponent: () => import('../menu-design/pages/menu-designer/menu-designer').then((m) => m.MenuDesignerPage),
      },
    ],
  },
  {
    path: 'backups',
    data: { breadcrumb: 'Backups' },
    title: 'Backups · EAS Platform',
    loadComponent: () => import('./pages/backups/backups').then((m) => m.BackupsPage),
  },
  {
    path: 'audit',
    data: { breadcrumb: 'Platform audit' },
    title: 'Platform audit · EAS Platform',
    loadComponent: () => import('./pages/platform-audit/platform-audit').then((m) => m.PlatformAuditPage),
  },
  {
    path: 'account',
    data: { breadcrumb: 'My account' },
    loadChildren: () => import('../account/account.routes').then((m) => m.ACCOUNT_ROUTES),
  },
];
