using System.Data.Common;
using Microsoft.EntityFrameworkCore.Diagnostics;
using SaaS.SharedKernel;

namespace SaaS.Api.Infrastructure.Persistence;

/// <summary>
/// Binds PostgreSQL session variables locally to the active transaction so RLS policies
/// enforce tenant and user isolation and automatically reset on commit/rollback.
/// </summary>
public sealed class TenantTransactionInterceptor(ITenantContext tenantContext) : DbTransactionInterceptor
{
    public override DbTransaction TransactionStarted(
        DbConnection connection,
        TransactionEndEventData eventData,
        DbTransaction result)
    {
        using var cmd = ConfigureCommand(connection, result);
        cmd.ExecuteNonQuery();
        return result;
    }

    public override async ValueTask<DbTransaction> TransactionStartedAsync(
        DbConnection connection,
        TransactionEndEventData eventData,
        DbTransaction result,
        CancellationToken cancellationToken = default)
    {
        await using var cmd = ConfigureCommand(connection, result);
        await cmd.ExecuteNonQueryAsync(cancellationToken);
        return result;
    }

    private DbCommand ConfigureCommand(DbConnection connection, DbTransaction? transaction)
    {
        var cmd = connection.CreateCommand();
        cmd.Transaction = transaction;
        cmd.CommandText =
            """
            SELECT
                set_config('app.current_user_id', @uid, true),
                set_config('app.current_tenant_id', @tid, true),
                set_config('app.bypass_rls', @bypass, true);
            """;

        var uidParam = cmd.CreateParameter();
        uidParam.ParameterName = "uid";
        uidParam.Value = tenantContext.UserId?.ToString() ?? string.Empty;
        cmd.Parameters.Add(uidParam);

        var tidParam = cmd.CreateParameter();
        tidParam.ParameterName = "tid";
        tidParam.Value = tenantContext.TenantId?.ToString() ?? string.Empty;
        cmd.Parameters.Add(tidParam);

        var bypassParam = cmd.CreateParameter();
        bypassParam.ParameterName = "bypass";
        bypassParam.Value = tenantContext.BypassRls ? "true" : "false";
        cmd.Parameters.Add(bypassParam);

        return cmd;
    }
}
