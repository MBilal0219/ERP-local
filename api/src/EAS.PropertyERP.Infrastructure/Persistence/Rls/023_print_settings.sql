-- Module 01d: print settings per document join the RLS policy (CompanyProfiles already are).
ALTER SECURITY POLICY security.TenantPolicy
    ADD FILTER PREDICATE security.fn_tenant_access(TenantId) ON dbo.PrintDocumentSettings,
    ADD BLOCK  PREDICATE security.fn_tenant_access(TenantId) ON dbo.PrintDocumentSettings AFTER INSERT,
    ADD BLOCK  PREDICATE security.fn_tenant_access(TenantId) ON dbo.PrintDocumentSettings AFTER UPDATE;
