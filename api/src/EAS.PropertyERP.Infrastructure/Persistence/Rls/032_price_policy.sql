-- Customer price policies join the RLS policy.
ALTER SECURITY POLICY security.TenantPolicy
    ADD FILTER PREDICATE security.fn_tenant_access(TenantId) ON dbo.PricePolicyVersions,
    ADD BLOCK  PREDICATE security.fn_tenant_access(TenantId) ON dbo.PricePolicyVersions AFTER INSERT,
    ADD BLOCK  PREDICATE security.fn_tenant_access(TenantId) ON dbo.PricePolicyVersions AFTER UPDATE,
    ADD FILTER PREDICATE security.fn_tenant_access(TenantId) ON dbo.PricePolicyRates,
    ADD BLOCK  PREDICATE security.fn_tenant_access(TenantId) ON dbo.PricePolicyRates AFTER INSERT,
    ADD BLOCK  PREDICATE security.fn_tenant_access(TenantId) ON dbo.PricePolicyRates AFTER UPDATE;
