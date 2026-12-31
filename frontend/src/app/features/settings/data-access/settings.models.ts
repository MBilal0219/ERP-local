/** Contracts of /api/users, /api/roles, /api/permissions, /api/audit (M03 §7). */

export interface Paged<T> {
  items: T[];
  total: number;
  page: number;
  pageSize: number;
}

export interface RoleRef {
  id: string;
  name: string;
}

export type UserStatus = 'Active' | 'Invited' | 'Deactivated';

export interface UserRow {
  id: string;
  fullName: string;
  email: string;
  isOwner: boolean;
  status: UserStatus;
  roles: RoleRef[];
  /** Branch names, the default first. */
  branches: string[];
  lastLoginAt: string | null;
  joinedAt: string;
}

export interface InviteUser {
  email: string;
  fullName: string | null;
  roleIds: string[];
  /** Empty = head office. */
  branchIds: string[];
}

export interface CreateUser extends InviteUser {
  fullName: string;
  password: string;
}

export interface Role {
  id: string;
  name: string;
  description: string | null;
  isSystem: boolean;
  isOwnerRole: boolean;
  permissions: string[];
  userCount: number;
}

export interface SaveRole {
  name: string;
  description: string | null;
  permissions: string[];
}

export interface AuditRow {
  id: string;
  at: string;
  action: string;
  entityType: string | null;
  entityId: string | null;
  userId: string | null;
  userName: string | null;
  userEmail: string | null;
  ip: string | null;
  changesJson: string | null;
}

export interface AuditFilter {
  userId?: string | null;
  action?: string | null;
  from?: string | null;
  to?: string | null;
  entityId?: string | null;
  page: number;
  pageSize: number;
}

/** ERP module 02b: the access matrix as module → page → the permissions of that page. */
export interface AccessPermission {
  code: string;
  action: string;
  description: string;
  /** This permission shows the page and opens its route. */
  opensPage: boolean;
  /** Other pages it also opens or acts on. */
  alsoOn: string[];
}

export interface AccessPage {
  key: string;
  label: string;
  icon: string;
  permissions: AccessPermission[];
}

export interface AccessModule {
  code: string | null;
  name: string;
  pages: AccessPage[];
}

/** One user's access: what their roles give, their own Grant / Deny, and the result. */
export interface UserAccess {
  userId: string;
  isOwner: boolean;
  fromRoles: string[];
  grant: string[];
  deny: string[];
  effective: string[];
}
