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

export interface PermissionItem {
  code: string;
  action: string;
  description: string;
}

export interface PermissionGroup {
  module: string;
  permissions: PermissionItem[];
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
  page: number;
  pageSize: number;
}
