using System.Data;
using System.Data.Common;
using EAS.PropertyERP.Core.Tenancy;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace EAS.PropertyERP.Infrastructure.Persistence.Interceptors;

/// <summary>
/// Sets SQL Server SESSION_CONTEXT (TenantId / IsPlatform, read-only) every time a connection opens,
/// so RLS predicates see the request's tenant (M01 §4.5). Anonymous → nothing set → RLS returns zero rows.
/// Pooled connections are reset (sp_reset_connection) before reuse, which clears the session context.
/// </summary>
public sealed class TenantSessionContextInterceptor(ITenantContext tenant) : DbConnectionInterceptor
{
    private const string Sql =
        "EXEC sp_set_session_context @key = N'TenantId', @value = @tid, @read_only = 1; " +
        "EXEC sp_set_session_context @key = N'IsPlatform', @value = @plt, @read_only = 1;";

    public override void ConnectionOpened(DbConnection connection, ConnectionEndEventData eventData)
    {
        using var command = BuildCommand(connection);
        command?.ExecuteNonQuery();
    }

    public override async Task ConnectionOpenedAsync(DbConnection connection, ConnectionEndEventData eventData, CancellationToken cancellationToken = default)
    {
        await using var command = BuildCommand(connection);
        if (command is not null) await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private DbCommand? BuildCommand(DbConnection connection)
    {
        if (!tenant.HasTenant && !tenant.IsPlatform) return null;

        var command = connection.CreateCommand();
        command.CommandText = Sql;
        AddParameter(command, "@tid", DbType.Guid, tenant.TenantId.HasValue ? tenant.TenantId.Value : DBNull.Value);
        AddParameter(command, "@plt", DbType.Boolean, tenant.IsPlatform);
        return command;
    }

    private static void AddParameter(DbCommand command, string name, DbType type, object value)
    {
        var p = command.CreateParameter();
        p.ParameterName = name;
        p.DbType = type;
        p.Value = value;
        command.Parameters.Add(p);
    }
}
