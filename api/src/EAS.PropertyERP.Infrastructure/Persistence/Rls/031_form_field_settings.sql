-- The Form Designer's settings join the RLS policy.
ALTER SECURITY POLICY security.TenantPolicy
    ADD FILTER PREDICATE security.fn_tenant_access(TenantId) ON dbo.FormFieldSettings,
    ADD BLOCK  PREDICATE security.fn_tenant_access(TenantId) ON dbo.FormFieldSettings AFTER INSERT,
    ADD BLOCK  PREDICATE security.fn_tenant_access(TenantId) ON dbo.FormFieldSettings AFTER UPDATE;
