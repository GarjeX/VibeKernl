using Microsoft.EntityFrameworkCore;
using SaaS.Api.Infrastructure.Persistence;
using SaaS.Api.Infrastructure.Security;
using SaaS.Api.Infrastructure.Web;
using SaaS.Api.Modules.Memberships.Domain;
using SaaS.Api.Modules.Organizations.Domain;
using SaaS.Api.Modules.RBAC.Domain;
using SaaS.SharedKernel;
using Wolverine;

namespace SaaS.Api.Modules.Organizations.Endpoints;

public sealed record CreateOrganizationRequest(string Name, string Slug);
public sealed record UpdateOrganizationRequest(string Name, string Slug, string? SettingsJson);
public sealed record UpdateOrganizationStatusRequest(string Status, string Reason);

public static class OrganizationsEndpoints
{
    public static void MapOrganizationsEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/organizations")
            .WithTags("Organizations")
            .RequireAuthorization();

        group.MapGet("/", async (
            TenantContext tenantContext,
            AppDbContext db,
            CancellationToken ct) =>
        {
            if (tenantContext.UserId is not { } userId) return Results.Unauthorized();

            await using var tx = await db.Database.BeginTransactionAsync(ct);
            var orgs = await (
                from om in db.OrganizationMemberships.AsNoTracking()
                join o in db.Organizations.AsNoTracking() on om.TenantId equals o.Id
                where om.UserId == userId && om.Status == MembershipStatus.Active
                orderby o.Name
                select new
                {
                    o.Id,
                    o.Name,
                    o.Slug,
                    Status = o.Status.ToString(),
                    MembershipId = om.Id
                }
            ).ToListAsync(ct);
            await tx.CommitAsync(ct);

            return Results.Ok(orgs);
        });

        group.MapPost("/", async (
            CreateOrganizationRequest req,
            TenantContext tenantContext,
            AppDbContext db,
            IMessageBus bus,
            HttpContext httpContext,
            CancellationToken ct) =>
        {
            if (tenantContext.UserId is not { } userId) return Results.Unauthorized();
            if (string.IsNullOrWhiteSpace(req.Name) || string.IsNullOrWhiteSpace(req.Slug))
                return Result.Failure(Error.Validation("org.invalid_input", "Organization name and slug are required.")).ToProblemResult(httpContext);

            var normalizedSlug = req.Slug.Trim().ToLowerInvariant();
            tenantContext.EnableBypassRls();
            await using var tx = await db.Database.BeginTransactionAsync(ct);
            try
            {
                var slugExists = await db.Organizations.AnyAsync(o => o.Slug == normalizedSlug, ct);
                if (slugExists)
                {
                    await tx.RollbackAsync(ct);
                    return Result.Failure(Error.Conflict("org.slug_conflict", "Organization slug is already in use.")).ToProblemResult(httpContext);
                }

                var org = new Organization
                {
                    Name = req.Name.Trim(),
                    Slug = normalizedSlug,
                    Status = OrganizationStatus.Active,
                    CreatedByUserId = userId
                };
                db.Organizations.Add(org);

                var membership = new OrganizationMembership
                {
                    TenantId = org.Id,
                    UserId = userId,
                    Status = MembershipStatus.Active
                };
                db.OrganizationMemberships.Add(membership);

                Role? ownerRole = null;
                foreach (var (roleName, permKeys) in PermissionCatalog.DefaultTenantRolePermissions)
                {
                    var role = new Role
                    {
                        TenantId = org.Id,
                        Name = roleName,
                        Description = $"System {roleName} role",
                        IsSystemRole = true
                    };
                    db.Roles.Add(role);
                    if (roleName == "OrganizationOwner")
                        ownerRole = role;

                    foreach (var key in permKeys)
                    {
                        db.RolePermissions.Add(new RolePermission
                        {
                            TenantId = org.Id,
                            RoleId = role.Id,
                            PermissionKey = key
                        });
                    }
                }

                if (ownerRole is not null)
                {
                    db.MembershipRoles.Add(new MembershipRole
                    {
                        TenantId = org.Id,
                        MembershipId = membership.Id,
                        RoleId = ownerRole.Id,
                        ScopeId = null,
                        AssignedByUserId = userId
                    });
                }

                await db.SaveChangesAsync(ct);
                await bus.PublishAsync(new AuditLogIntegrationEvent(
                    org.Id, userId, null,
                    "organization.created", "Organization", org.Id.ToString(),
                    httpContext.Connection.RemoteIpAddress?.ToString(),
                    httpContext.Request.Headers.UserAgent.ToString(),
                    $"{{\"slug\":\"{org.Slug}\"}}",
                    DateTimeOffset.UtcNow));

                await tx.CommitAsync(ct);

                return Results.Created($"/api/v1/organizations/{org.Id}", new
                {
                    org.Id,
                    org.Name,
                    org.Slug,
                    Status = org.Status.ToString(),
                    org.CreatedAt
                });
            }
            finally
            {
                tenantContext.ClearBypassRls();
            }
        });

        group.MapGet("/{organizationId:guid}", async (
            Guid organizationId,
            AppDbContext db,
            CancellationToken ct) =>
        {
            await using var tx = await db.Database.BeginTransactionAsync(ct);
            var org = await db.Organizations.AsNoTracking()
                .Where(o => o.Id == organizationId)
                .Select(o => new
                {
                    o.Id,
                    o.Name,
                    o.Slug,
                    Status = o.Status.ToString(),
                    o.SettingsJson,
                    o.CreatedAt
                })
                .FirstOrDefaultAsync(ct);
            await tx.CommitAsync(ct);
            return org is null ? Results.NotFound() : Results.Ok(org);
        }).RequirePermission(PermissionCatalog.OrgRead);

        group.MapPatch("/{organizationId:guid}", async (
            Guid organizationId,
            UpdateOrganizationRequest req,
            ITenantContext tenantContext,
            AppDbContext db,
            IMessageBus bus,
            HttpContext httpContext,
            CancellationToken ct) =>
        {
            await using var tx = await db.Database.BeginTransactionAsync(ct);
            var org = await db.Organizations.FirstOrDefaultAsync(o => o.Id == organizationId, ct);
            if (org is null) return Results.NotFound();

            var normalizedSlug = req.Slug.Trim().ToLowerInvariant();
            if (normalizedSlug != org.Slug)
            {
                var slugConflict = await db.Organizations.AnyAsync(o => o.Slug == normalizedSlug && o.Id != organizationId, ct);
                if (slugConflict)
                    return Result.Failure(Error.Conflict("org.slug_conflict", "Organization slug is already in use.")).ToProblemResult(httpContext);
            }

            org.Name = req.Name.Trim();
            org.Slug = normalizedSlug;
            if (!string.IsNullOrWhiteSpace(req.SettingsJson))
                org.SettingsJson = req.SettingsJson;
            org.UpdatedAt = DateTimeOffset.UtcNow;

            await db.SaveChangesAsync(ct);
            await bus.PublishAsync(new AuditLogIntegrationEvent(
                organizationId, tenantContext.UserId, tenantContext.ScopeId,
                "organization.updated", "Organization", org.Id.ToString(),
                httpContext.Connection.RemoteIpAddress?.ToString(),
                httpContext.Request.Headers.UserAgent.ToString(),
                "{}",
                DateTimeOffset.UtcNow));
            await tx.CommitAsync(ct);

            return Results.Ok(new
            {
                org.Id,
                org.Name,
                org.Slug,
                Status = org.Status.ToString(),
                org.SettingsJson,
                org.CreatedAt
            });
        }).RequirePermission(PermissionCatalog.OrgUpdate);

        // Minimal Platform Control: Org Suspension / Reactivation
        app.MapPatch("/api/v1/platform/organizations/{organizationId:guid}/status", async (
            Guid organizationId,
            UpdateOrganizationStatusRequest req,
            TenantContext tenantContext,
            AppDbContext db,
            IMessageBus bus,
            HttpContext httpContext,
            CancellationToken ct) =>
        {
            if (tenantContext.UserId is not { } userId) return Results.Unauthorized();

            tenantContext.EnableBypassRls();
            await using var tx = await db.Database.BeginTransactionAsync(ct);
            try
            {
                var actor = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == userId, ct);
                if (actor is null || !actor.IsPlatformAdmin || actor.PlatformRole != "PlatformSuperAdmin")
                {
                    await tx.RollbackAsync(ct);
                    return Result.Failure(Error.Forbidden("platform.admin_required", "PlatformSuperAdmin role is required."))
                        .ToProblemResult(httpContext);
                }

                if (!Enum.TryParse<OrganizationStatus>(req.Status, true, out var newStatus))
                {
                    await tx.RollbackAsync(ct);
                    return Result.Failure(Error.Validation("org.invalid_status", "Status must be Active or Suspended."))
                        .ToProblemResult(httpContext);
                }

                var org = await db.Organizations.FirstOrDefaultAsync(o => o.Id == organizationId, ct);
                if (org is null)
                {
                    await tx.RollbackAsync(ct);
                    return Results.NotFound();
                }

                org.Status = newStatus;
                org.UpdatedAt = DateTimeOffset.UtcNow;
                await db.SaveChangesAsync(ct);

                await bus.PublishAsync(new AuditLogIntegrationEvent(
                    organizationId, userId, null,
                    $"platform.organization.{newStatus.ToString().ToLowerInvariant()}",
                    "Organization", org.Id.ToString(),
                    httpContext.Connection.RemoteIpAddress?.ToString(),
                    httpContext.Request.Headers.UserAgent.ToString(),
                    $"{{\"reason\":\"{req.Reason}\"}}",
                    DateTimeOffset.UtcNow));

                await tx.CommitAsync(ct);
                return Results.Ok(new { organizationId = org.Id, status = org.Status.ToString() });
            }
            finally
            {
                tenantContext.ClearBypassRls();
            }
        }).WithTags("Platform").RequireAuthorization();
    }
}
