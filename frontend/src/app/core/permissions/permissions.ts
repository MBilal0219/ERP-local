/** Mirror of the server permission catalog (api: Core/Security/Permissions.cs). UX only — the API is the authority. */
export const Permissions = {
  Users: { View: 'Users.View', Manage: 'Users.Manage' },
  Roles: { View: 'Roles.View', Manage: 'Roles.Manage' },
  Branches: { View: 'Branches.View', Manage: 'Branches.Manage', ViewAll: 'Branches.ViewAll' },
  Accounts: { View: 'Accounts.View', Manage: 'Accounts.Manage' },
  Parties: { View: 'Parties.View', Manage: 'Parties.Manage' },
  Vouchers: { View: 'Vouchers.View', Create: 'Vouchers.Create', Reverse: 'Vouchers.Reverse' },
  AccountReports: { View: 'AccountReports.View' },
  Periods: { Manage: 'Periods.Manage', PostToLocked: 'Periods.PostToLocked' },
  Products: { View: 'Products.View', Manage: 'Products.Manage' },
  Barcodes: { View: 'Barcodes.View', Print: 'Barcodes.Print', Manage: 'Barcodes.Manage' },
  Stock: { View: 'Stock.View', Manage: 'Stock.Manage', Post: 'Stock.Post' },
  Purchases: { View: 'Purchases.View', Manage: 'Purchases.Manage', Post: 'Purchases.Post' },
  Sales: { View: 'Sales.View', Manage: 'Sales.Manage', Post: 'Sales.Post' },
  Production: { View: 'Production.View', Manage: 'Production.Manage', Post: 'Production.Post' },
  Menu: { Design: 'Menu.Design' },
  Settings: { Manage: 'Settings.Manage' },
  Audit: { View: 'Audit.View' },
} as const;

export type PermissionCode = string;
