-- Module 05: Measurement Designer templates and their levels join the RLS policy.
ALTER SECURITY POLICY security.TenantPolicy
    ADD FILTER PREDICATE security.fn_tenant_access(TenantId) ON dbo.MeasureCombinations,
    ADD BLOCK  PREDICATE security.fn_tenant_access(TenantId) ON dbo.MeasureCombinations AFTER INSERT,
    ADD BLOCK  PREDICATE security.fn_tenant_access(TenantId) ON dbo.MeasureCombinations AFTER UPDATE,
    ADD FILTER PREDICATE security.fn_tenant_access(TenantId) ON dbo.MeasureCombinationLevels,
    ADD BLOCK  PREDICATE security.fn_tenant_access(TenantId) ON dbo.MeasureCombinationLevels AFTER INSERT,
    ADD BLOCK  PREDICATE security.fn_tenant_access(TenantId) ON dbo.MeasureCombinationLevels AFTER UPDATE;
