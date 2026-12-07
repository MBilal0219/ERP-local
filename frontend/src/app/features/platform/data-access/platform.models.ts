/** Contracts of /api/platform (M01 §6). Counts only — the platform never sees tenant business data. */

export type TenantStatus = 'Active' | 'Suspended' | 'Closed';

export interface TenantLimits {
  maxPlazas: number | null;
  maxUnits: number | null;
  maxUsers: number | null;
  supportExpiresOn: string | null;
  planCode: string | null;
}

export interface TenantRow {
  id: string;
  name: string;
  code: string;
  organizationId: string;
  organizationName: string | null;
  status: TenantStatus;
  ownerEmail: string | null;
  activeUsers: number;
  invitedUsers: number;
  plazas: number | null;
  units: number | null;
  supportExpiresOn: string | null;
  createdAt: string;
}

export interface TenantDetails extends TenantLimits {
  id: string;
  name: string;
  code: string;
  organizationId: string;
  organizationName: string | null;
  status: TenantStatus;
  suspensionReason: string | null;
  createdAt: string;
  owner: { userId: string; email: string; fullName: string; status: 'Active' | 'Invited' | 'Deactivated' } | null;
  activeUsers: number;
  invitedUsers: number;
  deactivatedUsers: number;
  roles: number;
  plazas: number | null;
  units: number | null;
  /** EAS's own testing tenant: every module, and new modules arrive here first. */
  receivesNewModules: boolean;
}

export interface CreateTenant {
  organizationId: string;
  name: string;
  code: string;
  ownerEmail: string;
  ownerFullName: string | null;
  /** Null = the owner is invited by email; set = the login is created with this password. */
  ownerPassword: string | null;
  limits: TenantLimits;
}

export interface UpdateTenant {
  organizationId: string;
  name: string;
  limits: TenantLimits;
}

/** A customer company; owns one or more tenants. */
export interface SaveOrganization {
  name: string;
  legalName: string | null;
  contactName: string | null;
  email: string | null;
  phone: string | null;
  address: string | null;
  city: string | null;
  country: string | null;
  taxNumber: string | null;
  notes: string | null;
}

export interface OrganizationRow {
  id: string;
  name: string;
  contactName: string | null;
  email: string | null;
  phone: string | null;
  city: string | null;
  tenants: number;
  createdAt: string;
}

export interface OrganizationTenant {
  id: string;
  name: string;
  code: string;
  status: TenantStatus;
}

export interface OrganizationDetails extends SaveOrganization {
  id: string;
  createdAt: string;
  tenants: OrganizationTenant[];
}

export interface PlatformAuditRow {
  id: string;
  at: string;
  action: string;
  tenantId: string | null;
  tenantName: string | null;
  userId: string | null;
  userEmail: string | null;
  entityType: string | null;
  entityId: string | null;
  ip: string | null;
  changesJson: string | null;
}

/** One switchable ERP module of a tenant (ERP module 02). */
export interface ModuleSwitch {
  code: string;
  name: string;
  description: string;
  dependsOn: string[];
  requiredBy: string[];
  isAvailable: boolean;
  isEnabled: boolean;
  changedAt: string | null;
}
