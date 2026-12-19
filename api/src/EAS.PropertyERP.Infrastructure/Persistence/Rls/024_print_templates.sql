-- Module 01d print designer: print templates join the RLS policy.
ALTER SECURITY POLICY security.TenantPolicy
    ADD FILTER PREDICATE security.fn_tenant_access(TenantId) ON dbo.PrintTemplates,
    ADD BLOCK  PREDICATE security.fn_tenant_access(TenantId) ON dbo.PrintTemplates AFTER INSERT,
    ADD BLOCK  PREDICATE security.fn_tenant_access(TenantId) ON dbo.PrintTemplates AFTER UPDATE;
