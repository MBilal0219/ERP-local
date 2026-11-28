-- M03: add the tenant-owned access tables to the RLS policy created by 001.
ALTER SECURITY POLICY security.TenantPolicy
    ADD FILTER PREDICATE security.fn_tenant_access(TenantId) ON dbo.Roles,
    ADD BLOCK  PREDICATE security.fn_tenant_access(TenantId) ON dbo.Roles AFTER INSERT,
    ADD BLOCK  PREDICATE security.fn_tenant_access(TenantId) ON dbo.Roles AFTER UPDATE,
    ADD FILTER PREDICATE security.fn_tenant_access(TenantId) ON dbo.RolePermissions,
    ADD BLOCK  PREDICATE security.fn_tenant_access(TenantId) ON dbo.RolePermissions AFTER INSERT,
    ADD BLOCK  PREDICATE security.fn_tenant_access(TenantId) ON dbo.RolePermissions AFTER UPDATE,
    ADD FILTER PREDICATE security.fn_tenant_access(TenantId) ON dbo.UserRoles,
    ADD BLOCK  PREDICATE security.fn_tenant_access(TenantId) ON dbo.UserRoles AFTER INSERT,
    ADD BLOCK  PREDICATE security.fn_tenant_access(TenantId) ON dbo.UserRoles AFTER UPDATE,
    ADD FILTER PREDICATE security.fn_tenant_access(TenantId) ON dbo.UserPlazaAccess,
    ADD BLOCK  PREDICATE security.fn_tenant_access(TenantId) ON dbo.UserPlazaAccess AFTER INSERT,
    ADD BLOCK  PREDICATE security.fn_tenant_access(TenantId) ON dbo.UserPlazaAccess AFTER UPDATE;
