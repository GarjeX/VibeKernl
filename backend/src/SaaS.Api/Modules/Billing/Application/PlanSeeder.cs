using Microsoft.EntityFrameworkCore;
using SaaS.Api.Infrastructure.Persistence;
using SaaS.Api.Modules.Billing.Domain;

namespace SaaS.Api.Modules.Billing.Application;

public static class PlanSeeder
{
    public static async Task SeedAsync(AppDbContext db, CancellationToken ct = default)
    {
        var existingCodes = await db.Plans.AsNoTracking().Select(p => p.Code).ToListAsync(ct);
        var set = new HashSet<string>(existingCodes, StringComparer.OrdinalIgnoreCase);

        var defaults = new List<Plan>
        {
            new()
            {
                Code = "free",
                Name = "Free",
                MonthlyPriceCents = 0,
                AnnualPriceCents = 0,
                TrialDays = 0,
                EntitlementsJson = """{"sso":false,"auditRetentionDays":7,"customRoles":false}""",
                QuotaLimitsJson = """{"users":3,"sub_scopes":2,"storage_bytes":104857600,"api_requests":10000,"background_jobs":100}"""
            },
            new()
            {
                Code = "basic",
                Name = "Basic",
                MonthlyPriceCents = 2900,
                AnnualPriceCents = 29000,
                TrialDays = 14,
                EntitlementsJson = """{"sso":false,"auditRetentionDays":30,"customRoles":true}""",
                QuotaLimitsJson = """{"users":15,"sub_scopes":10,"storage_bytes":10737418240,"api_requests":100000,"background_jobs":2000}"""
            },
            new()
            {
                Code = "professional",
                Name = "Professional",
                MonthlyPriceCents = 9900,
                AnnualPriceCents = 99000,
                TrialDays = 14,
                EntitlementsJson = """{"sso":true,"auditRetentionDays":90,"customRoles":true}""",
                QuotaLimitsJson = """{"users":100,"sub_scopes":100,"storage_bytes":107374182400,"api_requests":1000000,"background_jobs":25000}"""
            },
            new()
            {
                Code = "enterprise",
                Name = "Enterprise",
                MonthlyPriceCents = 29900,
                AnnualPriceCents = 299000,
                TrialDays = 30,
                EntitlementsJson = """{"sso":true,"auditRetentionDays":365,"customRoles":true}""",
                QuotaLimitsJson = """{"users":null,"sub_scopes":null,"storage_bytes":null,"api_requests":null,"background_jobs":null}"""
            }
        };

        var added = false;
        foreach (var plan in defaults)
        {
            if (!set.Contains(plan.Code))
            {
                db.Plans.Add(plan);
                added = true;
            }
        }

        if (added)
        {
            await db.SaveChangesAsync(ct);
        }
    }
}
