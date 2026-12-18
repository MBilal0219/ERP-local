-- Notifications (the bell) join the RLS policy. Rows are per user; the service filters by user on top of the tenant.
ALTER SECURITY POLICY security.TenantPolicy
    ADD FILTER PREDICATE security.fn_tenant_access(TenantId) ON dbo.Notifications,
    ADD BLOCK  PREDICATE security.fn_tenant_access(TenantId) ON dbo.Notifications AFTER INSERT,
    ADD BLOCK  PREDICATE security.fn_tenant_access(TenantId) ON dbo.Notifications AFTER UPDATE;
