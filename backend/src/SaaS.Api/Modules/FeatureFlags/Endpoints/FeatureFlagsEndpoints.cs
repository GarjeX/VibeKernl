using Microsoft.EntityFrameworkCore;
using SaaS.Api.Infrastructure.Persistence;
using SaaS.Api.Infrastructure.Security;
using SaaS.Api.Modules.FeatureFlags.Application;
using SaaS.Api.Modules.FeatureFlags.Domain;
using SaaS.SharedKernel;
using Wolverine;

namespace SaaS.Api.Modules.FeatureFlags.Endpoints;

public sealed record SetTenantFeatureFlagRequest(bool IsEnabled, string? Reason);

public static class FeatureFlagsEndpoints
{
    public static void MapFeatureFlagsEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/organizations/{organizationId:guid}/feature-flags")
            .WithTags("FeatureFlags")
            .RequireAuthorization();

        group.MapGet("/", async (Guid organizationId, AppDbContext db, FeatureFlagService flagService, CancellationToken ct) =>
        {
            await using var tx = await db.Database.BeginTransactionAsync(ct);
            var flags = await db.FeatureFlags.AsNoTracking().OrderBy(f => f.Key).ToListAsync(ct);
            var results = new List<object>(flags.Count);
            foreach (var f in flags)
            {
                var enabled = await flagService.IsEnabledAsync(organizationId, f.Key, ct);
                results.Add(new { f.Key, f.Name, f.Description, enabled });
            }
            await tx.CommitAsync(ct);
            return Results.Ok(results);
        }).RequirePermission(PermissionCatalog.FlagsRead);

        group.MapGet("/{flagKey}", async (Guid organizationId, string flagKey, AppDbContext db, FeatureFlagService flagService, CancellationToken ct) =>
        {
            await using var tx = await db.Database.BeginTransactionAsync(ct);
            var enabled = await flagService.IsEnabledAsync(organizationId, flagKey, ct);
            await tx.CommitAsync(ct);
            return Results.Ok(new { flagKey, enabled });
        }).RequirePermission(PermissionCatalog.FlagsRead);

        group.MapPut("/{flagKey}", async (
            Guid organizationId,
            string flagKey,
            SetTenantFeatureFlagRequest req,
            ITenantContext tenantContext,
            AppDbContext db,
            IMessageBus bus,
            CancellationToken ct) =>
        {
            await using var tx = await db.Database.BeginTransactionAsync(ct);
            var rule = await db.FeatureFlagRules.FirstOrDefaultAsync(r => r.TenantId == organizationId && r.FlagKey == flagKey, ct);
            if (rule is null)
            {
                rule = new FeatureFlagRule
                {
                    TenantId = organizationId,
                    FlagKey = flagKey,
                    IsEnabled = req.IsEnabled,
                    Reason = req.Reason
                };
                db.FeatureFlagRules.Add(rule);
            }
            else
            {
                rule.IsEnabled = req.IsEnabled;
                rule.Reason = req.Reason;
                rule.UpdatedAt = DateTimeOffset.UtcNow;
            }

            db.FeatureFlagHistory.Add(new FeatureFlagHistory
            {
                FlagKey = flagKey,
                TenantId = organizationId,
                ActorUserId = tenantContext.UserId,
                NewValue = req.IsEnabled,
                Reason = req.Reason
            });

            await db.SaveChangesAsync(ct);
            await bus.PublishAsync(new FeatureFlagUpdatedIntegrationEvent(flagKey, organizationId));
            await tx.CommitAsync(ct);

            return Results.Ok(new { flagKey, enabled = req.IsEnabled });
        }).RequirePermission(PermissionCatalog.FlagsManage);
    }
}
