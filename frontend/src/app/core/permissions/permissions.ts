/** Mirror of the server permission catalog (api: Core/Security/Permissions.cs). UX only — the API is the authority. */
export const Permissions = {
  Users: { View: 'Users.View', Manage: 'Users.Manage' },
  Roles: { View: 'Roles.View', Manage: 'Roles.Manage' },
  Branches: { View: 'Branches.View', Manage: 'Branches.Manage', ViewAll: 'Branches.ViewAll' },
  Plazas: { View: 'Plazas.View', Manage: 'Plazas.Manage' },
  Settings: { Manage: 'Settings.Manage' },
  Audit: { View: 'Audit.View' },
} as const;

export type PermissionCode = string;
