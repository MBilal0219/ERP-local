ALTER SECURITY POLICY security.TenantPolicy
    DROP FILTER PREDICATE ON dbo.Notifications,
    DROP BLOCK  PREDICATE ON dbo.Notifications AFTER INSERT,
    DROP BLOCK  PREDICATE ON dbo.Notifications AFTER UPDATE;
