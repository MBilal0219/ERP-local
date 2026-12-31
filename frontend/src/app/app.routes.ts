import { Routes } from '@angular/router';
import { authGuard } from './core/auth/guards/auth.guard';
import { platformGuard, tenantGuard } from './core/auth/guards/platform.guard';
import { permissionGuard } from './core/permissions/permission.guard';
import { Permissions } from './core/permissions/permissions';
import { AUTH_ROUTES } from './features/auth/auth.routes';

export const routes: Routes = [
  { path: '', pathMatch: 'full', redirectTo: 'app' },
  ...AUTH_ROUTES,
  {
    path: 'app',
    canActivate: [authGuard, tenantGuard],
    loadComponent: () => import('./core/layout/app-layout/app-layout').then((m) => m.AppLayout),
    children: [
      {
        path: '',
        pathMatch: 'full',
        title: 'Dashboard · EAS ERP',
        data: { breadcrumb: 'Dashboard' },
        loadComponent: () => import('./features/dashboard/pages/tenant-home/tenant-home').then((m) => m.TenantHomePage),
      },
      {
        path: 'accounts',
        data: { breadcrumb: 'Accounts' },
        loadChildren: () => import('./features/accounts/accounts.routes').then((m) => m.ACCOUNTS_ROUTES),
      },
      // Reachable only with the PRODUCTS module on (its permissions do not exist otherwise).
      {
        path: 'products',
        canActivate: [permissionGuard(Permissions.Products.View)],
        data: { breadcrumb: 'Products' },
        loadChildren: () => import('./features/products/products.routes').then((m) => m.PRODUCTS_ROUTES),
      },
      // Reachable only with the STOCK module on (its permissions do not exist otherwise).
      {
        path: 'stock',
        canActivate: [permissionGuard(Permissions.Stock.View)],
        data: { breadcrumb: 'Stock' },
        loadChildren: () => import('./features/stock/stock.routes').then((m) => m.STOCK_ROUTES),
      },
      // Reachable only with the PURCHASING module on (its permissions do not exist otherwise).
      {
        path: 'purchasing',
        canActivate: [permissionGuard(Permissions.Purchases.View)],
        data: { breadcrumb: 'Purchasing' },
        loadChildren: () => import('./features/purchasing/purchasing.routes').then((m) => m.PURCHASING_ROUTES),
      },
      // Reachable only with the SALES module on (its permissions do not exist otherwise).
      {
        path: 'sales',
        canActivate: [permissionGuard(Permissions.Sales.View)],
        data: { breadcrumb: 'Sales' },
        loadChildren: () => import('./features/sales/sales.routes').then((m) => m.SALES_ROUTES),
      },
      // Reachable only with the PRODUCTION module on (its permissions do not exist otherwise).
      {
        path: 'production',
        canActivate: [permissionGuard(Permissions.Production.View)],
        data: { breadcrumb: 'Production' },
        loadChildren: () => import('./features/production/production.routes').then((m) => m.PRODUCTION_ROUTES),
      },
      {
        path: 'account',
        data: { breadcrumb: 'My account' },
        loadChildren: () => import('./features/account/account.routes').then((m) => m.ACCOUNT_ROUTES),
      },
      {
        path: 'search',
        data: { breadcrumb: 'Search' },
        loadChildren: () => import('./features/search/search.routes').then((m) => m.SEARCH_ROUTES),
      },
      {
        path: 'notifications',
        data: { breadcrumb: 'Notifications' },
        loadChildren: () => import('./features/notifications/notifications.routes').then((m) => m.NOTIFICATIONS_ROUTES),
      },
      {
        path: 'settings',
        data: { breadcrumb: 'Administration' },
        loadChildren: () => import('./features/settings/settings.routes').then((m) => m.SETTINGS_ROUTES),
      },
    ],
  },
  {
    path: 'platform',
    canActivate: [authGuard, platformGuard],
    loadComponent: () => import('./core/layout/platform-layout/platform-layout').then((m) => m.PlatformLayout),
    data: { breadcrumb: 'Platform' },
    loadChildren: () => import('./features/platform/platform.routes').then((m) => m.PLATFORM_ROUTES),
  },
  { path: '**', redirectTo: 'app' },
];
