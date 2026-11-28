using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using SaaS.Api.Infrastructure.Persistence;
using SaaS.Api.Modules.Usage.Contracts;
using SaaS.Api.Modules.Usage.Domain;
using SaaS.SharedKernel;
using Wolverine;

namespace SaaS.Api.Modules.Usage.Application;

public sealed class QuotaService(AppDbContext db, IMessageBus bus) : IQuotaService
{
    private sealed record CounterUpdateRow(long CurrentValue, long? LimitValue);

    public async Task<Result> TryConsumeAsync(
        Guid tenantId,
        string metricKey,
        long delta = 1,
        string? resourceId = null,
        CancellationToken ct = default)
    {
        var now = DateTimeOffset.UtcNow;
        var periodStart = new DateTimeOffset(now.Year, now.Month, 1, 0, 0, 0, TimeSpan.Zero);
        var periodEnd = periodStart.AddMonths(1);

        // Ensure counter row exists for current billing period (seeded from active subscription plan or Free plan)
        var exists = await db.UsageCounters.AnyAsync(c => c.TenantId == tenantId && c.MetricKey == metricKey, ct);
        if (!exists)
        {
            var limit = await ResolvePlanLimitAsync(tenantId, metricKey, ct);
            try
            {
                db.UsageCounters.Add(new UsageCounter
                {
                    TenantId = tenantId,
                    MetricKey = metricKey,
                    PeriodStart = periodStart,
                    PeriodEnd = periodEnd,
                    CurrentValue = 0,
                    LimitValue = limit
                });
                await db.SaveChangesAsync(ct);
            }
            catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
            {
                // Concurrent initialization won; continue to atomic UPDATE
                db.ChangeTracker.Clear();
            }
        }

        // Atomic concurrency-safe quota increment
        var updated = await db.Database
            .SqlQueryRaw<CounterUpdateRow>(
                """
                UPDATE usage_counters
                SET current_value = current_value + {0},
                    updated_at = NOW()
                WHERE tenant_id = {1}
                  AND metric_key = {2}
                  AND (limit_value IS NULL OR current_value + {0} <= limit_value)
                RETURNING current_value AS "CurrentValue", limit_value AS "LimitValue";
                """,
                delta,
                tenantId,
                metricKey)
            .ToListAsync(ct);

        if (updated.Count == 0)
        {
            return Result.Failure(new Error(
                "usage.quota_exceeded",
                $"Quota exceeded for metric '{metricKey}'. Please upgrade your plan.",
                ErrorType.Conflict));
        }

        var row = updated[0];
        db.UsageRecords.Add(new UsageRecord
        {
            TenantId = tenantId,
            MetricKey = metricKey,
            Delta = delta,
            ResourceId = resourceId
        });
        await db.SaveChangesAsync(ct);

        if (row.LimitValue is { } lim && lim > 0)
        {
            var pct = (int)((row.CurrentValue * 100L) / lim);
            var prevPct = (int)(((row.CurrentValue - delta) * 100L) / lim);
            int? crossed = pct >= 100 && prevPct < 100 ? 100
                : pct >= 95 && prevPct < 95 ? 95
                : pct >= 80 && prevPct < 80 ? 80
                : null;

            if (crossed is { } threshold)
            {
                await bus.PublishAsync(new QuotaThresholdIntegrationEvent(
                    tenantId, metricKey, row.CurrentValue, lim, threshold, DateTimeOffset.UtcNow));
            }
        }

        return Result.Success();
    }

    private async Task<long?> ResolvePlanLimitAsync(Guid tenantId, string metricKey, CancellationToken ct)
    {
        var sub = await db.Subscriptions.AsNoTracking().FirstOrDefaultAsync(s => s.TenantId == tenantId, ct);
        var plan = sub is not null
            ? await db.Plans.AsNoTracking().FirstOrDefaultAsync(p => p.Id == sub.PlanId, ct)
            : await db.Plans.AsNoTracking().FirstOrDefaultAsync(p => p.Code == "free", ct);

        if (plan is null) return null;

        using var doc = JsonDocument.Parse(plan.QuotaLimitsJson);
        if (doc.RootElement.TryGetProperty(metricKey, out var prop) && prop.ValueKind == JsonValueKind.Number)
            return prop.GetInt64();
        return null;
    }
}
