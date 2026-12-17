-- Module 08: purchases and their lines join the RLS policy.
ALTER SECURITY POLICY security.TenantPolicy
    ADD FILTER PREDICATE security.fn_tenant_access(TenantId) ON dbo.Purchases,
    ADD BLOCK  PREDICATE security.fn_tenant_access(TenantId) ON dbo.Purchases AFTER INSERT,
    ADD BLOCK  PREDICATE security.fn_tenant_access(TenantId) ON dbo.Purchases AFTER UPDATE;
ALTER SECURITY POLICY security.TenantPolicy
    ADD FILTER PREDICATE security.fn_tenant_access(TenantId) ON dbo.PurchaseLines,
    ADD BLOCK  PREDICATE security.fn_tenant_access(TenantId) ON dbo.PurchaseLines AFTER INSERT,
    ADD BLOCK  PREDICATE security.fn_tenant_access(TenantId) ON dbo.PurchaseLines AFTER UPDATE;
