-- Module 10: sales invoices, their lines, the batches each line took and the sales rules join the RLS policy.
ALTER SECURITY POLICY security.TenantPolicy
    ADD FILTER PREDICATE security.fn_tenant_access(TenantId) ON dbo.SaleInvoices,
    ADD BLOCK  PREDICATE security.fn_tenant_access(TenantId) ON dbo.SaleInvoices AFTER INSERT,
    ADD BLOCK  PREDICATE security.fn_tenant_access(TenantId) ON dbo.SaleInvoices AFTER UPDATE;
ALTER SECURITY POLICY security.TenantPolicy
    ADD FILTER PREDICATE security.fn_tenant_access(TenantId) ON dbo.SaleLines,
    ADD BLOCK  PREDICATE security.fn_tenant_access(TenantId) ON dbo.SaleLines AFTER INSERT,
    ADD BLOCK  PREDICATE security.fn_tenant_access(TenantId) ON dbo.SaleLines AFTER UPDATE;
ALTER SECURITY POLICY security.TenantPolicy
    ADD FILTER PREDICATE security.fn_tenant_access(TenantId) ON dbo.SaleLineBatches,
    ADD BLOCK  PREDICATE security.fn_tenant_access(TenantId) ON dbo.SaleLineBatches AFTER INSERT,
    ADD BLOCK  PREDICATE security.fn_tenant_access(TenantId) ON dbo.SaleLineBatches AFTER UPDATE;
ALTER SECURITY POLICY security.TenantPolicy
    ADD FILTER PREDICATE security.fn_tenant_access(TenantId) ON dbo.SalesSettings,
    ADD BLOCK  PREDICATE security.fn_tenant_access(TenantId) ON dbo.SalesSettings AFTER INSERT,
    ADD BLOCK  PREDICATE security.fn_tenant_access(TenantId) ON dbo.SalesSettings AFTER UPDATE;
