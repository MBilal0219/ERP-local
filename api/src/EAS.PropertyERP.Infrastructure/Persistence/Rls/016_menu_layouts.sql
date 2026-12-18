-- Module 02b: company and role sidebars join the RLS policy.
ALTER SECURITY POLICY security.TenantPolicy
    ADD FILTER PREDICATE security.fn_tenant_access(TenantId) ON dbo.MenuLayouts,
    ADD BLOCK  PREDICATE security.fn_tenant_access(TenantId) ON dbo.MenuLayouts AFTER INSERT,
    ADD BLOCK  PREDICATE security.fn_tenant_access(TenantId) ON dbo.MenuLayouts AFTER UPDATE;
