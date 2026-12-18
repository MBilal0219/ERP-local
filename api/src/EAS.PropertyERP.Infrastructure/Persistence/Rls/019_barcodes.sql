-- Module 06b: barcodes, barcode rules and the company profile join the RLS policy.
ALTER SECURITY POLICY security.TenantPolicy
    ADD FILTER PREDICATE security.fn_tenant_access(TenantId) ON dbo.Barcodes,
    ADD BLOCK  PREDICATE security.fn_tenant_access(TenantId) ON dbo.Barcodes AFTER INSERT,
    ADD BLOCK  PREDICATE security.fn_tenant_access(TenantId) ON dbo.Barcodes AFTER UPDATE,
    ADD FILTER PREDICATE security.fn_tenant_access(TenantId) ON dbo.BarcodeSettings,
    ADD BLOCK  PREDICATE security.fn_tenant_access(TenantId) ON dbo.BarcodeSettings AFTER INSERT,
    ADD BLOCK  PREDICATE security.fn_tenant_access(TenantId) ON dbo.BarcodeSettings AFTER UPDATE,
    ADD FILTER PREDICATE security.fn_tenant_access(TenantId) ON dbo.CompanyProfiles,
    ADD BLOCK  PREDICATE security.fn_tenant_access(TenantId) ON dbo.CompanyProfiles AFTER INSERT,
    ADD BLOCK  PREDICATE security.fn_tenant_access(TenantId) ON dbo.CompanyProfiles AFTER UPDATE;
