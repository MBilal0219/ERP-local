-- Module 05: the company's inventory switches join the RLS policy.
ALTER SECURITY POLICY security.TenantPolicy
    ADD FILTER PREDICATE security.fn_tenant_access(TenantId) ON dbo.InventorySettings,
    ADD BLOCK  PREDICATE security.fn_tenant_access(TenantId) ON dbo.InventorySettings AFTER INSERT,
    ADD BLOCK  PREDICATE security.fn_tenant_access(TenantId) ON dbo.InventorySettings AFTER UPDATE;
