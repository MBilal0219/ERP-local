-- Sales tax: the on/off switch and the dated rates join the RLS policy.
ALTER SECURITY POLICY security.TenantPolicy
    ADD FILTER PREDICATE security.fn_tenant_access(TenantId) ON dbo.TaxSettings,
    ADD BLOCK  PREDICATE security.fn_tenant_access(TenantId) ON dbo.TaxSettings AFTER INSERT,
    ADD BLOCK  PREDICATE security.fn_tenant_access(TenantId) ON dbo.TaxSettings AFTER UPDATE,
    ADD FILTER PREDICATE security.fn_tenant_access(TenantId) ON dbo.TaxRates,
    ADD BLOCK  PREDICATE security.fn_tenant_access(TenantId) ON dbo.TaxRates AFTER INSERT,
    ADD BLOCK  PREDICATE security.fn_tenant_access(TenantId) ON dbo.TaxRates AFTER UPDATE;
