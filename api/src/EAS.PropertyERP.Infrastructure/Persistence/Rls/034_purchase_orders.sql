-- Purchase orders and their lines join the RLS policy.
ALTER SECURITY POLICY security.TenantPolicy
    ADD FILTER PREDICATE security.fn_tenant_access(TenantId) ON dbo.PurchaseOrders,
    ADD BLOCK  PREDICATE security.fn_tenant_access(TenantId) ON dbo.PurchaseOrders AFTER INSERT,
    ADD BLOCK  PREDICATE security.fn_tenant_access(TenantId) ON dbo.PurchaseOrders AFTER UPDATE,
    ADD FILTER PREDICATE security.fn_tenant_access(TenantId) ON dbo.PurchaseOrderLines,
    ADD BLOCK  PREDICATE security.fn_tenant_access(TenantId) ON dbo.PurchaseOrderLines AFTER INSERT,
    ADD BLOCK  PREDICATE security.fn_tenant_access(TenantId) ON dbo.PurchaseOrderLines AFTER UPDATE;
