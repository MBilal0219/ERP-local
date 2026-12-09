-- Module 04: cheques and their events join the RLS policy.
ALTER SECURITY POLICY security.TenantPolicy
    ADD FILTER PREDICATE security.fn_tenant_access(TenantId) ON dbo.Cheques,
    ADD BLOCK  PREDICATE security.fn_tenant_access(TenantId) ON dbo.Cheques AFTER INSERT,
    ADD BLOCK  PREDICATE security.fn_tenant_access(TenantId) ON dbo.Cheques AFTER UPDATE,
    ADD FILTER PREDICATE security.fn_tenant_access(TenantId) ON dbo.ChequeEvents,
    ADD BLOCK  PREDICATE security.fn_tenant_access(TenantId) ON dbo.ChequeEvents AFTER INSERT,
    ADD BLOCK  PREDICATE security.fn_tenant_access(TenantId) ON dbo.ChequeEvents AFTER UPDATE;
