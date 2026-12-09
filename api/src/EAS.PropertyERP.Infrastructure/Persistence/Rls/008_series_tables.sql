-- Series engine: document numbering series and their counters join the RLS policy.
ALTER SECURITY POLICY security.TenantPolicy
    ADD FILTER PREDICATE security.fn_tenant_access(TenantId) ON dbo.DocumentSeries,
    ADD BLOCK  PREDICATE security.fn_tenant_access(TenantId) ON dbo.DocumentSeries AFTER INSERT,
    ADD BLOCK  PREDICATE security.fn_tenant_access(TenantId) ON dbo.DocumentSeries AFTER UPDATE,
    ADD FILTER PREDICATE security.fn_tenant_access(TenantId) ON dbo.DocumentSeriesCounters,
    ADD BLOCK  PREDICATE security.fn_tenant_access(TenantId) ON dbo.DocumentSeriesCounters AFTER INSERT,
    ADD BLOCK  PREDICATE security.fn_tenant_access(TenantId) ON dbo.DocumentSeriesCounters AFTER UPDATE;
