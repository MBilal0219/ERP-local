import type { MenuGroup, MenuItem } from '../../layout/menu.config';
/** Contracts of /api/auth (docs/modules/02-authentication.md §6). */

export interface TokenResponse {
  accessToken: string;
  expiresAt: string;
}

export interface TenantOption {
  id: string;
  name: string;
}

export interface LoginResponse {
  requiresTenantSelection: boolean;
  accessToken: string | null;
  expiresAt: string | null;
  tenants: TenantOption[] | null;
  preAuthToken: string | null;
  preAuthExpiresAt: string | null;
  /** An administrator typed the password: choose your own with changeToken before any session starts. */
  requiresPasswordChange: boolean;
  changeToken: string | null;
  changeExpiresAt: string | null;
}

export interface MeResponse {
  user: { id: string; fullName: string; email: string };
  session: { type: 'tenant' | 'platform'; tenant: { id: string; name: string } | null };
  memberships: { tenantId: string; name: string }[];
  permissions: string[];
  isOwner: boolean;
  /** Codes of the modules switched on for the organization. */
  modules: string[];
  /** Active branches this user may work in. */
  branches: MeBranch[];
  /** The user's sidebar, filtered by the server (ERP module 02b); empty for a platform session. */
  menu: MenuGroup[];
  /** Pages hidden from the sidebar that the user may still open: the search palette (Ctrl+K) lists them. */
  menuHidden?: MenuItem[];
}

export interface MeBranch {
  id: string;
  code: string;
  name: string;
  isHeadOffice: boolean;
  isDefault: boolean;
  /** Module 04: the cash account this branch's cash vouchers start with. */
  defaultCashAccountId: string | null;
}

export interface InviteInfo {
  email: string;
  tenantName: string;
  existingUser: boolean;
}

/** Tenant choice after a multi-tenant login; lives only in memory. */
export interface PendingSelection {
  tenants: TenantOption[];
  preAuthToken: string;
  expiresAt: string;
}

export type LoginOutcome = 'signed-in' | 'select-tenant' | 'change-password';
