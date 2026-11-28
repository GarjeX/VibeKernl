using Microsoft.EntityFrameworkCore;
using SaaS.Api.Infrastructure.Persistence;
using SaaS.Api.Infrastructure.Security;
using SaaS.Api.Modules.Notifications.Domain;
using SaaS.SharedKernel;

namespace SaaS.Api.Modules.Notifications.Endpoints;

public sealed record UpdateNotificationPreferenceRequest(string Category, bool InAppEnabled, bool EmailEnabled);

public static class NotificationsEndpoints
{
    public static void MapNotificationsEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/organizations/{organizationId:guid}/notifications")
            .WithTags("Notifications")
            .RequireAuthorization();

        group.MapGet("/", async (Guid organizationId, ITenantContext tenantContext, AppDbContext db, CancellationToken ct) =>
        {
            await using var tx = await db.Database.BeginTransactionAsync(ct);
            var items = await db.Notifications.AsNoTracking()
                .Where(n => n.TenantId == organizationId && (n.UserId == null || n.UserId == tenantContext.UserId))
                .OrderByDescending(n => n.CreatedAt)
                .Take(50)
                .ToListAsync(ct);

            var unreadCount = items.Count(n => !n.IsRead);
            await tx.CommitAsync(ct);
            return Results.Ok(new { unreadCount, items });
        }).RequirePermission(PermissionCatalog.NotificationsRead);

        group.MapPost("/{notificationId:guid}/read", async (Guid organizationId, Guid notificationId, AppDbContext db, CancellationToken ct) =>
        {
            await using var tx = await db.Database.BeginTransactionAsync(ct);
            var n = await db.Notifications.FirstOrDefaultAsync(x => x.TenantId == organizationId && x.Id == notificationId, ct);
            if (n is null) return Results.NotFound();

            n.IsRead = true;
            n.ReadAt = DateTimeOffset.UtcNow;
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
            return Results.NoContent();
        }).RequirePermission(PermissionCatalog.NotificationsManage);

        group.MapPost("/read-all", async (Guid organizationId, ITenantContext tenantContext, AppDbContext db, CancellationToken ct) =>
        {
            await using var tx = await db.Database.BeginTransactionAsync(ct);
            var unread = await db.Notifications
                .Where(n => n.TenantId == organizationId && !n.IsRead && (n.UserId == null || n.UserId == tenantContext.UserId))
                .ToListAsync(ct);

            var now = DateTimeOffset.UtcNow;
            foreach (var n in unread)
            {
                n.IsRead = true;
                n.ReadAt = now;
            }
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
            return Results.NoContent();
        }).RequirePermission(PermissionCatalog.NotificationsManage);

        group.MapDelete("/{notificationId:guid}", async (Guid organizationId, Guid notificationId, AppDbContext db, CancellationToken ct) =>
        {
            await using var tx = await db.Database.BeginTransactionAsync(ct);
            var n = await db.Notifications.FirstOrDefaultAsync(x => x.TenantId == organizationId && x.Id == notificationId, ct);
            if (n is null) return Results.NotFound();
            db.Notifications.Remove(n);
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
            return Results.NoContent();
        }).RequirePermission(PermissionCatalog.NotificationsManage);

        group.MapGet("/preferences", async (Guid organizationId, ITenantContext tenantContext, AppDbContext db, CancellationToken ct) =>
        {
            if (tenantContext.UserId is not { } userId) return Results.Unauthorized();
            await using var tx = await db.Database.BeginTransactionAsync(ct);
            var prefs = await db.NotificationPreferences.AsNoTracking()
                .Where(p => p.TenantId == organizationId && p.UserId == userId)
                .ToListAsync(ct);
            await tx.CommitAsync(ct);
            return Results.Ok(prefs);
        }).RequirePermission(PermissionCatalog.NotificationsRead);

        group.MapPut("/preferences", async (Guid organizationId, UpdateNotificationPreferenceRequest req, ITenantContext tenantContext, AppDbContext db, CancellationToken ct) =>
        {
            if (tenantContext.UserId is not { } userId) return Results.Unauthorized();
            await using var tx = await db.Database.BeginTransactionAsync(ct);
            var pref = await db.NotificationPreferences
                .FirstOrDefaultAsync(p => p.TenantId == organizationId && p.UserId == userId && p.Category == req.Category, ct);

            if (pref is null)
            {
                pref = new NotificationPreference
                {
                    TenantId = organizationId,
                    UserId = userId,
                    Category = req.Category,
                    InAppEnabled = req.InAppEnabled,
                    EmailEnabled = req.EmailEnabled
                };
                db.NotificationPreferences.Add(pref);
            }
            else
            {
                pref.InAppEnabled = req.InAppEnabled;
                pref.EmailEnabled = req.EmailEnabled;
                pref.UpdatedAt = DateTimeOffset.UtcNow;
            }
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
            return Results.Ok(pref);
        }).RequirePermission(PermissionCatalog.NotificationsManage);
    }
}
