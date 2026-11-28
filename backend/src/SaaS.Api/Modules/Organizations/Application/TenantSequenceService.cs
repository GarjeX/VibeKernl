using Microsoft.EntityFrameworkCore;
using SaaS.Api.Infrastructure.Persistence;

namespace SaaS.Api.Modules.Organizations.Application;

/// <summary>
/// Atomic, gapless per-tenant sequence generator backed by PostgreSQL INSERT ... ON CONFLICT DO UPDATE.
/// </summary>
public sealed class TenantSequenceService(AppDbContext db)
{
    public async Task<long> NextAsync(Guid tenantId, string sequenceName, CancellationToken ct = default)
    {
        var result = await db.Database
            .SqlQueryRaw<long>(
                """
                INSERT INTO tenant_sequences (tenant_id, sequence_name, current_value, updated_at)
                VALUES ({0}, {1}, 1, NOW())
                ON CONFLICT (tenant_id, sequence_name)
                DO UPDATE SET current_value = tenant_sequences.current_value + 1, updated_at = NOW()
                RETURNING current_value AS "Value";
                """,
                tenantId,
                sequenceName)
            .SingleAsync(ct);

        return result;
    }
}
