import { Routes } from '@angular/router';
import { permissionGuard } from '../../core/permissions/permission.guard';
import { Permissions } from '../../core/permissions/permissions';

/** /app/products (Products.View, checked by the parent route). Modules 05–06b: units of measure, categories & families, colours & sizes, products and their BOMs, barcode settings. */
export const PRODUCTS_ROUTES: Routes = [
  { path: '', pathMatch: 'full', redirectTo: 'items' },
  {
    path: 'items',
    data: { breadcrumb: 'Products' },
    children: [
      { path: '', title: 'Products · EAS ERP', loadComponent: () => import('./pages/products-list/products-list').then((m) => m.ProductsListPage) },
      {
        path: 'new',
        data: { breadcrumb: 'New product' },
        title: 'New product · EAS ERP',
        loadComponent: () => import('./pages/product-form/product-form').then((m) => m.ProductFormPage),
      },
      {
        path: 'import',
        data: { breadcrumb: 'Import from Excel' },
        title: 'Import products · EAS ERP',
        canActivate: [permissionGuard(Permissions.Products.Manage)],
        loadComponent: () => import('./pages/product-import/product-import').then((m) => m.ProductImportPage),
      },
      {
        path: ':id',
        data: { breadcrumb: 'Product' },
        title: 'Product · EAS ERP',
        loadComponent: () => import('./pages/product-form/product-form').then((m) => m.ProductFormPage),
      },
      {
        path: ':id/bom',
        data: { breadcrumb: 'Bill of materials' },
        title: 'Bill of materials · EAS ERP',
        loadComponent: () => import('./pages/product-bom/product-bom').then((m) => m.ProductBomPage),
      },
    ],
  },
  {
    path: 'catalog',
    data: { breadcrumb: 'Categories & families' },
    title: 'Categories & families · EAS ERP',
    loadComponent: () => import('./pages/catalog-setup/catalog-setup').then((m) => m.CatalogSetupPage),
  },
  {
    path: 'variants',
    data: { breadcrumb: 'Colours & sizes' },
    title: 'Colours & sizes · EAS ERP',
    loadComponent: () => import('./pages/variant-attributes/variant-attributes').then((m) => m.VariantAttributesPage),
  },
  {
    path: 'print-labels',
    title: 'Print labels · EAS ERP',
    data: { breadcrumb: 'Print labels' },
    canActivate: [permissionGuard(Permissions.Barcodes.Print)],
    loadComponent: () => import('./pages/print-labels/print-labels').then((m) => m.PrintLabelsPage),
  },
  {
    path: 'barcodes',
    data: { breadcrumb: 'Barcode settings' },
    canActivate: [permissionGuard(Permissions.Barcodes.View)],
    children: [
      {
        path: '',
        title: 'Barcode settings · EAS ERP',
        loadComponent: () => import('./pages/barcode-settings/barcode-settings').then((m) => m.BarcodeSettingsPage),
      },
      {
        path: 'templates/new',
        data: { breadcrumb: 'New label template' },
        title: 'New label template · EAS ERP',
        canActivate: [permissionGuard(Permissions.Barcodes.Manage)],
        loadComponent: () => import('./pages/label-designer/label-designer').then((m) => m.LabelDesignerPage),
      },
      {
        path: 'templates/:id',
        data: { breadcrumb: 'Label template' },
        title: 'Label template · EAS ERP',
        loadComponent: () => import('./pages/label-designer/label-designer').then((m) => m.LabelDesignerPage),
      },
    ],
  },
  {
    path: 'form-designer',
    data: { breadcrumb: 'Form designer' },
    title: 'Form designer · EAS ERP',
    loadComponent: () => import('./pages/form-designer/form-designer').then((m) => m.FormDesignerPage),
  },
  {
    path: 'settings',
    data: { breadcrumb: 'Inventory control' },
    title: 'Inventory control · EAS ERP',
    loadComponent: () => import('./pages/inventory-control/inventory-control').then((m) => m.InventoryControlPage),
  },
  {
    path: 'measurements',
    data: { breadcrumb: 'Measurement designer' },
    children: [
      {
        path: '', title: 'Measurement designer · EAS ERP',
        loadComponent: () => import('./pages/measurement-designer/measurement-designer').then((m) => m.MeasurementDesignerPage),
      },
      {
        path: ':id', data: { breadcrumb: 'Combination' }, title: 'Measurement designer · EAS ERP',
        loadComponent: () => import('./pages/measurement-designer/measurement-designer').then((m) => m.MeasurementDesignerPage),
      },
    ],
  },
  {
    path: 'units',
    data: { breadcrumb: 'Units of measure' },
    children: [
      { path: '', title: 'Units of measure · EAS ERP', loadComponent: () => import('./pages/units-setup/units-setup').then((m) => m.UnitsSetupPage) },
      {
        path: ':id',
        data: { breadcrumb: 'Unit' },
        title: 'Units of measure · EAS ERP',
        loadComponent: () => import('./pages/units-setup/units-setup').then((m) => m.UnitsSetupPage),
      },
    ],
  },
];
