using Microsoft.EntityFrameworkCore;
using SaaS.Api.Infrastructure.Persistence;
using SaaS.Api.Infrastructure.Security;
using SaaS.SharedKernel;

namespace SaaS.Api.Modules.AuditLogs.Endpoints;

public static class AuditLogsEndpoints
{
    public static void MapAuditLogsEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/v1/organizations/{organizationId:guid}/audit-logs", async (
            Guid organizationId,
            string? action,
            Guid? actorUserId,
            Guid? scopeId,
            int page,
            int pageSize,
            AppDbContext db,
            CancellationToken ct) =>
        {
            page = Math.Max(1, page);
            pageSize = pageSize <= 0 ? 25 : Math.Min(100, pageSize);

            await using var tx = await db.Database.BeginTransactionAsync(ct);
            var query = db.AuditLogs.AsNoTracking().Where(a => a.TenantId == organizationId);

            if (!string.IsNullOrWhiteSpace(action))
                query = query.Where(a => a.Action.Contains(action.Trim()));
            if (actorUserId is { } actor)
                query = query.Where(a => a.ActorUserId == actor);
            if (scopeId is { } scope)
                query = query.Where(a => a.ScopeId == scope);

            var totalCount = await query.CountAsync(ct);
            var items = await query
                .OrderByDescending(a => a.CreatedAt)
                .Skip((page - 1) * pageSize)
                .Take(pageSize)
                .ToListAsync(ct);
            await tx.CommitAsync(ct);

            return Results.Ok(new PagedResponse<object>(items, page, pageSize, totalCount));
        })
        .WithTags("AuditLogs")
        .RequireAuthorization()
        .RequirePermission(PermissionCatalog.AuditRead);
    }
}
