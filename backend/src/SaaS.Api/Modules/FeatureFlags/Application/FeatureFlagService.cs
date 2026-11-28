using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Hybrid;
using SaaS.Api.Infrastructure.Persistence;
using SaaS.SharedKernel;

namespace SaaS.Api.Modules.FeatureFlags.Application;

public sealed class FeatureFlagService(AppDbContext db, HybridCache cache)
{
    public async Task<bool> IsEnabledAsync(Guid tenantId, string flagKey, CancellationToken ct = default)
    {
        var cacheKey = $"ff:{tenantId}:{flagKey}";
        return await cache.GetOrCreateAsync(
            cacheKey,
            async token => await EvaluateUncachedAsync(tenantId, flagKey, token),
            new HybridCacheEntryOptions { Expiration = TimeSpan.FromMinutes(5) },
            cancellationToken: ct);
    }

    public async Task InvalidateAsync(Guid? tenantId, string flagKey, CancellationToken ct = default)
    {
        if (tenantId is { } tid)
        {
            await cache.RemoveAsync($"ff:{tid}:{flagKey}", ct);
        }
    }

    private async Task<bool> EvaluateUncachedAsync(Guid tenantId, string flagKey, CancellationToken ct)
    {
        // Priority: Organization Override > Plan Targeting > Percentage Rollout > Global Default
        var rule = await db.FeatureFlagRules.AsNoTracking()
            .FirstOrDefaultAsync(r => r.TenantId == tenantId && r.FlagKey == flagKey, ct);
        if (rule is not null)
            return rule.IsEnabled;

        var flag = await db.FeatureFlags.AsNoTracking()
            .FirstOrDefaultAsync(f => f.Key == flagKey, ct);
        if (flag is null)
            return false;

        if (!string.IsNullOrWhiteSpace(flag.TargetPlanCodesJson))
        {
            var sub = await db.Subscriptions.AsNoTracking().FirstOrDefaultAsync(s => s.TenantId == tenantId, ct);
            var plan = sub is not null
                ? await db.Plans.AsNoTracking().FirstOrDefaultAsync(p => p.Id == sub.PlanId, ct)
                : await db.Plans.AsNoTracking().FirstOrDefaultAsync(p => p.Code == "free", ct);

            if (plan is not null)
            {
                var targetPlans = JsonSerializer.Deserialize<List<string>>(flag.TargetPlanCodesJson) ?? [];
                if (targetPlans.Contains(plan.Code, StringComparer.OrdinalIgnoreCase))
                    return true;
            }
        }

        if (flag.RolloutPercentage > 0)
        {
            var hash = SHA256.HashData(Encoding.UTF8.GetBytes($"{tenantId}:{flagKey}"));
            var bucket = BitConverter.ToUInt32(hash, 0) % 100;
            if (bucket < (uint)flag.RolloutPercentage)
                return true;
        }

        return flag.GlobalDefaultEnabled;
    }
}

public sealed class FeatureFlagInvalidationHandler(FeatureFlagService flagService)
{
    public Task Handle(FeatureFlagUpdatedIntegrationEvent message, CancellationToken ct) =>
        flagService.InvalidateAsync(message.TenantId, message.FlagKey, ct);
}
