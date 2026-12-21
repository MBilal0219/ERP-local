import { Routes } from '@angular/router';
import { permissionGuard } from '../../core/permissions/permission.guard';
import { Permissions as P } from '../../core/permissions/permissions';

const can = (code: string) => [permissionGuard(code)];

/**
 * /app/accounts/* (ERP module 03). URLs follow the sidebar groups: chart/*, transactions/*, cash-bank/*, reports/*, setup/*.
 * Reachable only with the ACCOUNTS module on: its permissions do not exist otherwise. */
export const ACCOUNTS_ROUTES: Routes = [
  { path: '', pathMatch: 'full', redirectTo: 'chart' },
  {
    // No guard here: parties need Parties.View only, so each child carries its own.
    path: 'chart',
    data: { breadcrumb: 'Chart of accounts' },
    children: [
      { path: '', canActivate: can(P.Accounts.View), title: 'Chart of accounts · EAS ERP', loadComponent: () => import('./pages/chart/chart').then((m) => m.ChartPage) },
      {
        path: 'new', canActivate: can(P.Accounts.Manage), data: { breadcrumb: 'New' }, title: 'New account · EAS ERP',
        loadComponent: () => import('./pages/account-form/account-form').then((m) => m.AccountFormPage),
      },
      {
        path: 'heads',
        canActivate: can(P.Accounts.View),
        data: { breadcrumb: 'Account heads' },
        children: [
          { path: '', title: 'Account heads · EAS ERP', loadComponent: () => import('./pages/heads/heads').then((m) => m.HeadsPage) },
          {
            path: 'new', canActivate: can(P.Accounts.Manage), data: { breadcrumb: 'New head' }, title: 'New account head · EAS ERP',
            loadComponent: () => import('./pages/head-form/head-form').then((m) => m.HeadFormPage),
          },
          {
            path: ':id', canActivate: can(P.Accounts.Manage), data: { breadcrumb: 'Edit head' }, title: 'Edit account head · EAS ERP',
            loadComponent: () => import('./pages/head-form/head-form').then((m) => m.HeadFormPage),
          },
        ],
      },
      {
        path: 'sub-accounts',
        canActivate: can(P.Accounts.View),
        data: { breadcrumb: 'Sub accounts' },
        children: [
          { path: '', title: 'Sub accounts · EAS ERP', loadComponent: () => import('./pages/sub-accounts/sub-accounts').then((m) => m.SubAccountsPage) },
          {
            path: 'new', canActivate: can(P.Accounts.Manage), data: { breadcrumb: 'New sub account' }, title: 'New sub account · EAS ERP',
            loadComponent: () => import('./pages/sub-account-form/sub-account-form').then((m) => m.SubAccountFormPage),
          },
        ],
      },
      {
        path: 'parties',
        canActivate: can(P.Parties.View),
        data: { breadcrumb: 'Parties' },
        children: [
          { path: '', title: 'Parties · EAS ERP', loadComponent: () => import('./pages/parties-list/parties-list').then((m) => m.PartiesListPage) },
          {
            path: 'new', canActivate: can(P.Parties.Manage), data: { breadcrumb: 'New party' }, title: 'New party · EAS ERP',
            loadComponent: () => import('./pages/party-form/party-form').then((m) => m.PartyFormPage),
          },
          {
            path: ':id', data: { breadcrumb: 'Party' }, title: 'Party · EAS ERP',
            loadComponent: () => import('./pages/party-form/party-form').then((m) => m.PartyFormPage),
          },
        ],
      },
      {
        path: ':id', canActivate: can(P.Accounts.Manage), data: { breadcrumb: 'Edit' }, title: 'Edit account · EAS ERP',
        loadComponent: () => import('./pages/account-form/account-form').then((m) => m.AccountFormPage),
      },
    ],
  },
  {
    path: 'transactions',
    data: { breadcrumb: 'Transactions' },
    children: [
      { path: '', pathMatch: 'full', redirectTo: 'vouchers' },
      {
        path: 'vouchers',
        canActivate: can(P.Vouchers.View),
        data: { breadcrumb: 'Vouchers' },
        children: [
          { path: '', title: 'Vouchers · EAS ERP', loadComponent: () => import('./pages/vouchers-list/vouchers-list').then((m) => m.VouchersListPage) },
          {
            path: 'new/:kind', canActivate: can(P.Vouchers.Create), data: { breadcrumb: 'New voucher' }, title: 'New voucher · EAS ERP',
            loadComponent: () => import('./pages/voucher-form/voucher-form').then((m) => m.VoucherFormPage),
          },
          {
            path: ':id', data: { breadcrumb: 'Voucher' }, title: 'Voucher · EAS ERP',
            loadComponent: () => import('./pages/voucher-detail/voucher-detail').then((m) => m.VoucherDetailPage),
          },
        ],
      },
      {
        path: 'ledger',
        canActivate: can(P.AccountReports.View),
        data: { breadcrumb: 'Ledger' },
        title: 'Ledger · EAS ERP',
        children: [
          { path: '', loadComponent: () => import('./pages/ledger/ledger').then((m) => m.LedgerPage) },
          { path: ':accountId', loadComponent: () => import('./pages/ledger/ledger').then((m) => m.LedgerPage) },
        ],
      },
    ],
  },
  {
    path: 'cash-bank',
    data: { breadcrumb: 'Cash & bank' },
    children: [
      {
        path: '', canActivate: can(P.Accounts.View), title: 'Cash & bank · EAS ERP',
        loadComponent: () => import('./pages/cash-bank/cash-bank').then((m) => m.CashBankPage),
      },
      {
        path: 'book', canActivate: can(P.AccountReports.View), data: { breadcrumb: 'Cash & bank book' }, title: 'Cash & bank book · EAS ERP',
        loadComponent: () => import('./pages/cash-book/cash-book').then((m) => m.CashBookPage),
      },
      {
        path: 'cheques',
        canActivate: can(P.Vouchers.View),
        data: { breadcrumb: 'Cheques' },
        children: [
          { path: '', title: 'Cheques · EAS ERP', loadComponent: () => import('./pages/cheques-list/cheques-list').then((m) => m.ChequesListPage) },
          {
            path: 'new/:direction', canActivate: can(P.Vouchers.Create), data: { breadcrumb: 'New cheque' }, title: 'New cheque · EAS ERP',
            loadComponent: () => import('./pages/cheque-form/cheque-form').then((m) => m.ChequeFormPage),
          },
          {
            path: ':id', data: { breadcrumb: 'Cheque' }, title: 'Cheque · EAS ERP',
            loadComponent: () => import('./pages/cheque-detail/cheque-detail').then((m) => m.ChequeDetailPage),
          },
        ],
      },
    ],
  },
  {
    path: 'reports',
    canActivate: can(P.AccountReports.View),
    data: { breadcrumb: 'Financial reports' },
    children: [
      { path: '', pathMatch: 'full', redirectTo: 'trial-balance' },
      {
        path: 'trial-balance', data: { breadcrumb: 'Trial balance' }, title: 'Trial balance · EAS ERP',
        loadComponent: () => import('./pages/trial-balance/trial-balance').then((m) => m.TrialBalancePage),
      },
      {
        path: 'profit-and-loss', data: { breadcrumb: 'Profit and loss' }, title: 'Profit and loss · EAS ERP',
        loadComponent: () => import('./pages/profit-and-loss/profit-and-loss').then((m) => m.ProfitAndLossPage),
      },
      {
        path: 'balance-sheet', data: { breadcrumb: 'Balance sheet' }, title: 'Balance sheet · EAS ERP',
        loadComponent: () => import('./pages/balance-sheet/balance-sheet').then((m) => m.BalanceSheetPage),
      },
    ],
  },
  {
    path: 'setup',
    canActivate: can(P.Accounts.View),
    data: { breadcrumb: 'Setup' },
    children: [
      { path: '', pathMatch: 'full', redirectTo: 'financial-years' },
      {
        path: 'financial-years', data: { breadcrumb: 'Financial years' }, title: 'Financial years · EAS ERP',
        loadComponent: () => import('./pages/fiscal-years/fiscal-years').then((m) => m.FiscalYearsPage),
      },
      {
        path: 'control', data: { breadcrumb: 'Account control' }, title: 'Account Control · EAS ERP',
        loadComponent: () => import('./pages/account-control/account-control').then((m) => m.AccountControlPage),
      },
      {
        path: 'designer', data: { breadcrumb: 'Structure designer' }, title: 'Account Structure Designer · EAS ERP',
        loadComponent: () => import('./pages/structure-designer/structure-designer').then((m) => m.StructureDesignerPage),
      },
      {
        path: 'levels',
        data: { breadcrumb: 'Hierarchy levels' },
        children: [
          { path: '', title: 'Hierarchy levels · EAS ERP', loadComponent: () => import('./pages/levels-list/levels-list').then((m) => m.LevelsListPage) },
          {
            path: 'new', canActivate: can(P.Accounts.Manage), data: { breadcrumb: 'New' }, title: 'New level · EAS ERP',
            loadComponent: () => import('./pages/level-form/level-form').then((m) => m.LevelFormPage),
          },
          {
            path: ':id', canActivate: can(P.Accounts.Manage), data: { breadcrumb: 'Edit' }, title: 'Edit level · EAS ERP',
            loadComponent: () => import('./pages/level-form/level-form').then((m) => m.LevelFormPage),
          },
        ],
      },
      {
        path: 'types-currencies', data: { breadcrumb: 'Types & currencies' }, title: 'Account types, countries & currencies · EAS ERP',
        loadComponent: () => import('./pages/account-masters/account-masters').then((m) => m.AccountMastersPage),
      },
      {
        path: 'mappings', data: { breadcrumb: 'Account mappings' }, title: 'Account mappings · EAS ERP',
        loadComponent: () => import('./pages/mappings/mappings').then((m) => m.MappingsPage),
      },
      {
        path: 'tax', data: { breadcrumb: 'Sales tax' }, title: 'Sales tax · EAS ERP',
        loadComponent: () => import('./pages/tax/tax').then((m) => m.TaxPage),
      },
    ],
  },
];
