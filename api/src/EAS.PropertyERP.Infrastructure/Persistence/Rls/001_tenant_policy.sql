-- M01 §4.5 — Row-Level Security backstop for tenant-owned tables.
-- Rows are visible/writable only when SESSION_CONTEXT('TenantId') matches, or for platform sessions.
-- No session context (anonymous / missing tenant) => zero rows, writes blocked (fail closed).
-- Every new tenant table must be added to security.TenantPolicy by a new numbered script.
CREATE SCHEMA security;
GO
CREATE FUNCTION security.fn_tenant_access(@TenantId uniqueidentifier)
RETURNS TABLE WITH SCHEMABINDING
AS RETURN
    SELECT 1 AS allowed
    WHERE @TenantId = CAST(SESSION_CONTEXT(N'TenantId') AS uniqueidentifier)
       OR CAST(SESSION_CONTEXT(N'IsPlatform') AS bit) = 1;
GO
CREATE SECURITY POLICY security.TenantPolicy
    ADD FILTER PREDICATE security.fn_tenant_access(TenantId) ON dbo.AuditLog,
    ADD BLOCK  PREDICATE security.fn_tenant_access(TenantId) ON dbo.AuditLog AFTER INSERT,
    ADD BLOCK  PREDICATE security.fn_tenant_access(TenantId) ON dbo.AuditLog AFTER UPDATE
WITH (STATE = ON);
