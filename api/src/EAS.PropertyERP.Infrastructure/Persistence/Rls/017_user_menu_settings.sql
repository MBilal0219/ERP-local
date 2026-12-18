-- Module 02b step 4: one person's sidebar changes join the RLS policy.
ALTER SECURITY POLICY security.TenantPolicy
    ADD FILTER PREDICATE security.fn_tenant_access(TenantId) ON dbo.UserMenuSettings,
    ADD BLOCK  PREDICATE security.fn_tenant_access(TenantId) ON dbo.UserMenuSettings AFTER INSERT,
    ADD BLOCK  PREDICATE security.fn_tenant_access(TenantId) ON dbo.UserMenuSettings AFTER UPDATE;
