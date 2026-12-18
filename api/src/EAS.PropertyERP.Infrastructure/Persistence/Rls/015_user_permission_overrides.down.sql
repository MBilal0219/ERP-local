ALTER SECURITY POLICY security.TenantPolicy
    DROP FILTER PREDICATE ON dbo.UserPermissionOverrides,
    DROP BLOCK PREDICATE ON dbo.UserPermissionOverrides AFTER INSERT,
    DROP BLOCK PREDICATE ON dbo.UserPermissionOverrides AFTER UPDATE;
