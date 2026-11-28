using Microsoft.EntityFrameworkCore;
using SaaS.Api.Infrastructure.Persistence;
using SaaS.Api.Modules.RBAC.Domain;
using SaaS.SharedKernel;

namespace SaaS.Api.Modules.RBAC.Application;

public static class PermissionSyncService
{
    public static async Task SyncAsync(AppDbContext db, CancellationToken ct = default)
    {
        var existing = await db.Permissions.ToDictionaryAsync(p => p.Key, ct);
        foreach (var def in PermissionCatalog.All)
        {
            if (existing.TryGetValue(def.Key, out var row))
            {
                row.Module = def.Module;
                row.Description = def.Description;
            }
            else
            {
                db.Permissions.Add(new Permission
                {
                    Key = def.Key,
                    Module = def.Module,
                    Description = def.Description
                });
            }
        }
        await db.SaveChangesAsync(ct);
    }
}
