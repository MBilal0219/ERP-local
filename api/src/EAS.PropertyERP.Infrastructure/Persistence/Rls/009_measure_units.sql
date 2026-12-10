-- Module 05: units of measure join the RLS policy.
ALTER SECURITY POLICY security.TenantPolicy
    ADD FILTER PREDICATE security.fn_tenant_access(TenantId) ON dbo.MeasureUnits,
    ADD BLOCK  PREDICATE security.fn_tenant_access(TenantId) ON dbo.MeasureUnits AFTER INSERT,
    ADD BLOCK  PREDICATE security.fn_tenant_access(TenantId) ON dbo.MeasureUnits AFTER UPDATE;
