using System.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using SaaS.Api.Infrastructure.Persistence;

namespace SaaS.Api.Modules.Organizations.Application;

/// <summary>
/// Atomic, gapless per-tenant sequence generator backed by PostgreSQL INSERT ... ON CONFLICT DO UPDATE.
/// </summary>
public sealed class TenantSequenceService(AppDbContext db)
{
    public async Task<long> NextAsync(Guid tenantId, string sequenceName, CancellationToken ct = default)
    {
        var conn = db.Database.GetDbConnection();
        if (conn.State != ConnectionState.Open)
            await conn.OpenAsync(ct);

        await using var cmd = conn.CreateCommand();
        if (db.Database.CurrentTransaction is not null)
            cmd.Transaction = db.Database.CurrentTransaction.GetDbTransaction();

        cmd.CommandText = """
            INSERT INTO tenant_sequences (tenant_id, sequence_name, current_value, updated_at)
            VALUES (@tenantId, @sequenceName, 1, NOW())
            ON CONFLICT (tenant_id, sequence_name)
            DO UPDATE SET current_value = tenant_sequences.current_value + 1, updated_at = NOW()
            RETURNING current_value;
            """;

        var p1 = cmd.CreateParameter();
        p1.ParameterName = "@tenantId";
        p1.Value = tenantId;
        cmd.Parameters.Add(p1);

        var p2 = cmd.CreateParameter();
        p2.ParameterName = "@sequenceName";
        p2.Value = sequenceName;
        cmd.Parameters.Add(p2);

        var scalar = await cmd.ExecuteScalarAsync(ct);
        return Convert.ToInt64(scalar);
    }
}
