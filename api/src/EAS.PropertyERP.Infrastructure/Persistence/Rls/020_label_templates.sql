-- Module 06b step 2: label templates join the RLS policy.
ALTER SECURITY POLICY security.TenantPolicy
    ADD FILTER PREDICATE security.fn_tenant_access(TenantId) ON dbo.LabelTemplates,
    ADD BLOCK  PREDICATE security.fn_tenant_access(TenantId) ON dbo.LabelTemplates AFTER INSERT,
    ADD BLOCK  PREDICATE security.fn_tenant_access(TenantId) ON dbo.LabelTemplates AFTER UPDATE;
