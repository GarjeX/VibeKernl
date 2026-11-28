using Microsoft.EntityFrameworkCore;
using SaaS.Api.Modules.Billing.Application;
using SaaS.Api.Modules.RBAC.Application;

namespace SaaS.Api.Infrastructure.Persistence;

public static class DatabaseMigrator
{
    public static async Task MigrateAndSeedAsync(string migratorConnectionString, CancellationToken ct = default)
    {
        var optionsBuilder = new DbContextOptionsBuilder<AppDbContext>();
        optionsBuilder.UseNpgsql(migratorConnectionString);

        await using var db = new AppDbContext(optionsBuilder.Options);
        await db.Database.MigrateAsync(ct);
        await PermissionSyncService.SyncAsync(db, ct);
        await PlanSeeder.SeedAsync(db, ct);
    }
}
