-- Module 06b step 3: printer profiles and the label print log join the RLS policy.
ALTER SECURITY POLICY security.TenantPolicy
    ADD FILTER PREDICATE security.fn_tenant_access(TenantId) ON dbo.PrinterProfiles,
    ADD BLOCK  PREDICATE security.fn_tenant_access(TenantId) ON dbo.PrinterProfiles AFTER INSERT,
    ADD BLOCK  PREDICATE security.fn_tenant_access(TenantId) ON dbo.PrinterProfiles AFTER UPDATE,
    ADD FILTER PREDICATE security.fn_tenant_access(TenantId) ON dbo.LabelPrintLogs,
    ADD BLOCK  PREDICATE security.fn_tenant_access(TenantId) ON dbo.LabelPrintLogs AFTER INSERT,
    ADD BLOCK  PREDICATE security.fn_tenant_access(TenantId) ON dbo.LabelPrintLogs AFTER UPDATE;
