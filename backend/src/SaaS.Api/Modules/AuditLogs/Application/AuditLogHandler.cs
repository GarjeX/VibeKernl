using SaaS.Api.Infrastructure.Persistence;
using SaaS.Api.Modules.AuditLogs.Domain;
using SaaS.SharedKernel;

namespace SaaS.Api.Modules.AuditLogs.Application;

public sealed class AuditLogHandler(AppDbContext db, TenantContext tenantContext)
{
    public async Task Handle(AuditLogIntegrationEvent message, CancellationToken ct)
    {
        tenantContext.EnableBypassRls();
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        try
        {
            db.AuditLogs.Add(new AuditLog
            {
                TenantId = message.TenantId,
                ActorUserId = message.ActorUserId,
                ScopeId = message.ScopeId,
                Action = message.Action,
                ResourceType = message.ResourceType,
                ResourceId = message.ResourceId,
                IpAddress = message.IpAddress,
                UserAgent = message.UserAgent,
                MetadataJson = message.MetadataJson,
                CreatedAt = message.OccurredAtUtc
            });

            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
        }
        finally
        {
            tenantContext.ClearBypassRls();
        }
    }
}
