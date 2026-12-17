-- Module 07: stores, batches, stock ledger and stock documents join the RLS policy.
ALTER SECURITY POLICY security.TenantPolicy
    ADD FILTER PREDICATE security.fn_tenant_access(TenantId) ON dbo.Stores,
    ADD BLOCK  PREDICATE security.fn_tenant_access(TenantId) ON dbo.Stores AFTER INSERT,
    ADD BLOCK  PREDICATE security.fn_tenant_access(TenantId) ON dbo.Stores AFTER UPDATE;
ALTER SECURITY POLICY security.TenantPolicy
    ADD FILTER PREDICATE security.fn_tenant_access(TenantId) ON dbo.StockBatches,
    ADD BLOCK  PREDICATE security.fn_tenant_access(TenantId) ON dbo.StockBatches AFTER INSERT,
    ADD BLOCK  PREDICATE security.fn_tenant_access(TenantId) ON dbo.StockBatches AFTER UPDATE;
ALTER SECURITY POLICY security.TenantPolicy
    ADD FILTER PREDICATE security.fn_tenant_access(TenantId) ON dbo.StockLedger,
    ADD BLOCK  PREDICATE security.fn_tenant_access(TenantId) ON dbo.StockLedger AFTER INSERT,
    ADD BLOCK  PREDICATE security.fn_tenant_access(TenantId) ON dbo.StockLedger AFTER UPDATE;
ALTER SECURITY POLICY security.TenantPolicy
    ADD FILTER PREDICATE security.fn_tenant_access(TenantId) ON dbo.StockDocuments,
    ADD BLOCK  PREDICATE security.fn_tenant_access(TenantId) ON dbo.StockDocuments AFTER INSERT,
    ADD BLOCK  PREDICATE security.fn_tenant_access(TenantId) ON dbo.StockDocuments AFTER UPDATE;
ALTER SECURITY POLICY security.TenantPolicy
    ADD FILTER PREDICATE security.fn_tenant_access(TenantId) ON dbo.StockDocumentLines,
    ADD BLOCK  PREDICATE security.fn_tenant_access(TenantId) ON dbo.StockDocumentLines AFTER INSERT,
    ADD BLOCK  PREDICATE security.fn_tenant_access(TenantId) ON dbo.StockDocumentLines AFTER UPDATE;
