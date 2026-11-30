-- ERP module 02: branches and user-branch assignments join the RLS policy.
ALTER SECURITY POLICY security.TenantPolicy
    ADD FILTER PREDICATE security.fn_tenant_access(TenantId) ON dbo.Branches,
    ADD BLOCK  PREDICATE security.fn_tenant_access(TenantId) ON dbo.Branches AFTER INSERT,
    ADD BLOCK  PREDICATE security.fn_tenant_access(TenantId) ON dbo.Branches AFTER UPDATE,
    ADD FILTER PREDICATE security.fn_tenant_access(TenantId) ON dbo.UserBranches,
    ADD BLOCK  PREDICATE security.fn_tenant_access(TenantId) ON dbo.UserBranches AFTER INSERT,
    ADD BLOCK  PREDICATE security.fn_tenant_access(TenantId) ON dbo.UserBranches AFTER UPDATE;
