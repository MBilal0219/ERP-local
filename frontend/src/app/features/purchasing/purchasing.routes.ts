import { Route, Routes } from '@angular/router';
import { permissionGuard } from '../../core/permissions/permission.guard';
import { Permissions } from '../../core/permissions/permissions';
import { PurchaseKind } from './data-access/purchasing.api';

const list = () => import('./pages/purchases-list/purchases-list').then((m) => m.PurchasesListPage);
const form = () => import('./pages/purchase-form/purchase-form').then((m) => m.PurchaseFormPage);
const detail = () => import('./pages/purchase-detail/purchase-detail').then((m) => m.PurchaseDetailPage);

/** List, new, edit and view of one kind; every kind uses the same three pages, told apart by `kind`. */
function kindRoutes(path: string, kind: PurchaseKind | 'Order', plural: string, one: string, pages: Pick<Route, 'loadComponent'>[]): Route {
  const [listPage, formPage, detailPage] = pages;
  const data = { kind };
  return {
    path,
    data: { breadcrumb: plural },
    children: [
      { path: '', title: `${plural} · EAS ERP`, data, ...listPage },
      {
        path: 'new', data: { ...data, breadcrumb: `New ${one}` }, title: `New ${one} · EAS ERP`,
        canActivate: [permissionGuard(Permissions.Purchases.Manage)], ...formPage,
      },
      {
        path: ':id/edit', data: { ...data, breadcrumb: `Edit ${one}` }, title: `Edit ${one} · EAS ERP`,
        canActivate: [permissionGuard(Permissions.Purchases.Manage)], ...formPage,
      },
      { path: ':id', data: { ...data, breadcrumb: one[0].toUpperCase() + one.slice(1) }, title: `${one[0].toUpperCase() + one.slice(1)} · EAS ERP`, ...detailPage },
    ],
  };
}

const purchasePages = [{ loadComponent: list }, { loadComponent: form }, { loadComponent: detail }];

/**
 * /app/purchasing (Purchases.View, checked by the parent route). Module 08: order → receive (GRN) → bill, or goods and bill
 * on one purchase; and what is owed to vendors.
 */
export const PURCHASING_ROUTES: Routes = [
  { path: '', pathMatch: 'full', redirectTo: 'purchases' },
  kindRoutes('orders', 'Order', 'Purchase orders', 'purchase order', [
    { loadComponent: () => import('./pages/orders-list/orders-list').then((m) => m.OrdersListPage) },
    { loadComponent: form },
    { loadComponent: () => import('./pages/order-detail/order-detail').then((m) => m.OrderDetailPage) },
  ]),
  kindRoutes('grns', 'Grn', 'Goods received', 'GRN', purchasePages),
  kindRoutes('bills', 'Bill', 'Purchase bills', 'bill', purchasePages),
  kindRoutes('purchases', 'Direct', 'Purchases', 'purchase', purchasePages),
  kindRoutes('returns', 'Return', 'Purchase returns', 'purchase return', purchasePages),
  {
    path: 'payables',
    data: { breadcrumb: 'Payables' },
    title: 'Payables · EAS ERP',
    loadComponent: () => import('./pages/payables/payables').then((m) => m.PayablesPage),
  },
];
