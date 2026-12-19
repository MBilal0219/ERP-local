ALTER SECURITY POLICY security.TenantPolicy
    DROP FILTER PREDICATE ON dbo.PrintDocumentSettings,
    DROP BLOCK  PREDICATE ON dbo.PrintDocumentSettings AFTER INSERT,
    DROP BLOCK  PREDICATE ON dbo.PrintDocumentSettings AFTER UPDATE;
