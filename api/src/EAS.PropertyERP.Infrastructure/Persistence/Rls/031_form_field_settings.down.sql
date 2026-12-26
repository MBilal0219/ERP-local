-- Undo 031.
ALTER SECURITY POLICY security.TenantPolicy
    DROP FILTER PREDICATE ON dbo.FormFieldSettings,
    DROP BLOCK PREDICATE ON dbo.FormFieldSettings AFTER INSERT,
    DROP BLOCK PREDICATE ON dbo.FormFieldSettings AFTER UPDATE;
