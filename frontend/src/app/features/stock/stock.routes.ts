import { Routes } from '@angular/router';
import { permissionGuard } from '../../core/permissions/permission.guard';
import { Permissions } from '../../core/permissions/permissions';

/** /app/stock (Stock.View, checked by the parent route). Module 07: stock on hand, batches, stock documents and stores. */
export const STOCK_ROUTES: Routes = [
  { path: '', pathMatch: 'full', redirectTo: 'on-hand' },
  {
    path: 'on-hand',
    data: { breadcrumb: 'Stock on hand' },
    children: [
      { path: '', title: 'Stock on hand · EAS ERP', loadComponent: () => import('./pages/stock-on-hand/stock-on-hand').then((m) => m.StockOnHandPage) },
      {
        path: ':productId',
        data: { breadcrumb: 'Product stock' },
        title: 'Product stock · EAS ERP',
        loadComponent: () => import('./pages/product-stock/product-stock').then((m) => m.ProductStockPage),
      },
    ],
  },
  {
    path: 'documents',
    data: { breadcrumb: 'Stock documents' },
    children: [
      { path: '', title: 'Stock documents · EAS ERP', loadComponent: () => import('./pages/stock-documents/stock-documents').then((m) => m.StockDocumentsPage) },
      {
        path: 'new/:kind',
        data: { breadcrumb: 'New' },
        title: 'New stock document · EAS ERP',
        canActivate: [permissionGuard(Permissions.Stock.Post)],
        loadComponent: () => import('./pages/stock-document-form/stock-document-form').then((m) => m.StockDocumentFormPage),
      },
      {
        path: ':id',
        data: { breadcrumb: 'Document' },
        title: 'Stock document · EAS ERP',
        loadComponent: () => import('./pages/stock-document-detail/stock-document-detail').then((m) => m.StockDocumentDetailPage),
      },
    ],
  },
  {
    path: 'expiry',
    data: { breadcrumb: 'Batch expiry' },
    title: 'Batch expiry · EAS ERP',
    loadComponent: () => import('./pages/batch-expiry/batch-expiry').then((m) => m.BatchExpiryPage),
  },
  {
    path: 'stores',
    data: { breadcrumb: 'Stores' },
    title: 'Stores · EAS ERP',
    loadComponent: () => import('./pages/stores-setup/stores-setup').then((m) => m.StoresSetupPage),
  },
];
