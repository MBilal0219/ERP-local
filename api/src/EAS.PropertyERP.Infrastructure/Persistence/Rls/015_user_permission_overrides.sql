-- Module 02b: per-user Grant / Deny joins the RLS policy.
ALTER SECURITY POLICY security.TenantPolicy
    ADD FILTER PREDICATE security.fn_tenant_access(TenantId) ON dbo.UserPermissionOverrides,
    ADD BLOCK  PREDICATE security.fn_tenant_access(TenantId) ON dbo.UserPermissionOverrides AFTER INSERT,
    ADD BLOCK  PREDICATE security.fn_tenant_access(TenantId) ON dbo.UserPermissionOverrides AFTER UPDATE;
