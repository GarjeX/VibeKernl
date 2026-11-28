using Microsoft.EntityFrameworkCore;
using SaaS.Api.Infrastructure.Persistence;
using SaaS.Api.Infrastructure.Security;
using SaaS.SharedKernel;

namespace SaaS.Api.Modules.Usage.Endpoints;

public static class UsageEndpoints
{
    public static void MapUsageEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/organizations/{organizationId:guid}/usage")
            .WithTags("Usage")
            .RequireAuthorization();

        group.MapGet("/counters", async (Guid organizationId, AppDbContext db, CancellationToken ct) =>
        {
            await using var tx = await db.Database.BeginTransactionAsync(ct);
            var counters = await db.UsageCounters.AsNoTracking()
                .Where(c => c.TenantId == organizationId)
                .OrderBy(c => c.MetricKey)
                .ToListAsync(ct);
            await tx.CommitAsync(ct);
            return Results.Ok(counters);
        }).RequirePermission(PermissionCatalog.UsageRead);

        group.MapGet("/records", async (Guid organizationId, string? metricKey, int page, int pageSize, AppDbContext db, CancellationToken ct) =>
        {
            page = Math.Max(1, page);
            pageSize = pageSize <= 0 ? 25 : Math.Min(100, pageSize);

            await using var tx = await db.Database.BeginTransactionAsync(ct);
            var query = db.UsageRecords.AsNoTracking().Where(r => r.TenantId == organizationId);
            if (!string.IsNullOrWhiteSpace(metricKey))
                query = query.Where(r => r.MetricKey == metricKey.Trim());

            var totalCount = await query.CountAsync(ct);
            var items = await query.OrderByDescending(r => r.CreatedAt)
                .Skip((page - 1) * pageSize)
                .Take(pageSize)
                .ToListAsync(ct);
            await tx.CommitAsync(ct);

            return Results.Ok(new PagedResponse<object>(items, page, pageSize, totalCount));
        }).RequirePermission(PermissionCatalog.UsageRead);
    }
}
