using Microsoft.EntityFrameworkCore;
using SaaS.Api.Infrastructure.Persistence;
using SaaS.Api.Infrastructure.Security;
using SaaS.Api.Infrastructure.Web;
using SaaS.Api.Modules.RBAC.Domain;
using SaaS.SharedKernel;
using Wolverine;

namespace SaaS.Api.Modules.RBAC.Endpoints;

public sealed record UpsertRoleRequest(string Name, string? Description, IReadOnlyList<string> PermissionKeys);
public sealed record RoleAssignmentItem(Guid RoleId, Guid? ScopeId);
public sealed record AssignMemberRolesRequest(IReadOnlyList<RoleAssignmentItem> Assignments);

public static class RbacEndpoints
{
    public static void MapRbacEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/organizations/{organizationId:guid}")
            .WithTags("RBAC")
            .RequireAuthorization();

        group.MapGet("/permissions", async (Guid organizationId, AppDbContext db, CancellationToken ct) =>
        {
            await using var tx = await db.Database.BeginTransactionAsync(ct);
            var permissions = await db.Permissions.AsNoTracking()
                .OrderBy(p => p.Module).ThenBy(p => p.Key)
                .Select(p => new { p.Key, p.Module, p.Description })
                .ToListAsync(ct);
            await tx.CommitAsync(ct);
            return Results.Ok(permissions);
        }).RequirePermission(PermissionCatalog.RolesRead);

        group.MapGet("/roles", async (Guid organizationId, AppDbContext db, CancellationToken ct) =>
        {
            await using var tx = await db.Database.BeginTransactionAsync(ct);
            var roles = await db.Roles.AsNoTracking()
                .Where(r => r.TenantId == organizationId)
                .OrderByDescending(r => r.IsSystemRole).ThenBy(r => r.Name)
                .ToListAsync(ct);

            var roleIds = roles.Select(r => r.Id).ToList();
            var rolePerms = await db.RolePermissions.AsNoTracking()
                .Where(rp => roleIds.Contains(rp.RoleId))
                .ToListAsync(ct);
            await tx.CommitAsync(ct);

            var permLookup = rolePerms.GroupBy(rp => rp.RoleId)
                .ToDictionary(g => g.Key, g => g.Select(x => x.PermissionKey).ToList());

            return Results.Ok(roles.Select(r => new
            {
                r.Id,
                r.Name,
                r.Description,
                r.IsSystemRole,
                permissions = permLookup.GetValueOrDefault(r.Id, [])
            }));
        }).RequirePermission(PermissionCatalog.RolesRead);

        group.MapPost("/roles", async (
            Guid organizationId,
            UpsertRoleRequest req,
            ITenantContext tenantContext,
            AppDbContext db,
            IMessageBus bus,
            HttpContext httpContext,
            CancellationToken ct) =>
        {
            if (string.IsNullOrWhiteSpace(req.Name))
                return Result.Failure(Error.Validation("rbac.invalid_role_name", "Role name is required.")).ToProblemResult(httpContext);

            // Anti-privilege-escalation: actor cannot grant permissions they do not possess
            var unauthorizedPerms = req.PermissionKeys.Where(k => !tenantContext.HasPermission(k)).ToList();
            if (unauthorizedPerms.Count > 0)
            {
                return Result.Failure(Error.Forbidden(
                    "rbac.privilege_escalation_denied",
                    $"Cannot grant permissions you do not possess: {string.Join(", ", unauthorizedPerms)}"))
                    .ToProblemResult(httpContext);
            }

            await using var tx = await db.Database.BeginTransactionAsync(ct);
            var validKeys = await db.Permissions.AsNoTracking()
                .Where(p => req.PermissionKeys.Contains(p.Key))
                .Select(p => p.Key)
                .ToListAsync(ct);

            var role = new Role
            {
                TenantId = organizationId,
                Name = req.Name.Trim(),
                Description = req.Description?.Trim(),
                IsSystemRole = false
            };
            db.Roles.Add(role);
            foreach (var key in validKeys.Distinct())
            {
                db.RolePermissions.Add(new RolePermission
                {
                    TenantId = organizationId,
                    RoleId = role.Id,
                    PermissionKey = key
                });
            }

            await db.SaveChangesAsync(ct);
            await bus.PublishAsync(new AuditLogIntegrationEvent(
                organizationId, tenantContext.UserId, tenantContext.ScopeId,
                "role.created", "Role", role.Id.ToString(),
                httpContext.Connection.RemoteIpAddress?.ToString(),
                httpContext.Request.Headers.UserAgent.ToString(),
                $"{{\"name\":\"{role.Name}\"}}",
                DateTimeOffset.UtcNow));
            await tx.CommitAsync(ct);

            return Results.Created($"/api/v1/organizations/{organizationId}/roles/{role.Id}", new
            {
                role.Id,
                role.Name,
                role.Description,
                role.IsSystemRole,
                permissions = validKeys
            });
        }).RequirePermission(PermissionCatalog.RolesManage);

        group.MapPatch("/roles/{roleId:guid}", async (
            Guid organizationId,
            Guid roleId,
            UpsertRoleRequest req,
            ITenantContext tenantContext,
            AppDbContext db,
            IMessageBus bus,
            HttpContext httpContext,
            CancellationToken ct) =>
        {
            var unauthorizedPerms = req.PermissionKeys.Where(k => !tenantContext.HasPermission(k)).ToList();
            if (unauthorizedPerms.Count > 0)
            {
                return Result.Failure(Error.Forbidden(
                    "rbac.privilege_escalation_denied",
                    $"Cannot grant permissions you do not possess: {string.Join(", ", unauthorizedPerms)}"))
                    .ToProblemResult(httpContext);
            }

            await using var tx = await db.Database.BeginTransactionAsync(ct);
            var role = await db.Roles.FirstOrDefaultAsync(r => r.TenantId == organizationId && r.Id == roleId, ct);
            if (role is null) return Results.NotFound();
            if (role.IsSystemRole)
                return Result.Failure(Error.Conflict("rbac.system_role_immutable", "System roles cannot be modified.")).ToProblemResult(httpContext);

            role.Name = req.Name.Trim();
            role.Description = req.Description?.Trim();
            role.UpdatedAt = DateTimeOffset.UtcNow;

            var existingPerms = await db.RolePermissions.Where(rp => rp.RoleId == roleId).ToListAsync(ct);
            db.RolePermissions.RemoveRange(existingPerms);

            var validKeys = await db.Permissions.AsNoTracking()
                .Where(p => req.PermissionKeys.Contains(p.Key))
                .Select(p => p.Key)
                .ToListAsync(ct);

            foreach (var key in validKeys.Distinct())
            {
                db.RolePermissions.Add(new RolePermission
                {
                    TenantId = organizationId,
                    RoleId = role.Id,
                    PermissionKey = key
                });
            }

            await db.SaveChangesAsync(ct);
            await bus.PublishAsync(new AuditLogIntegrationEvent(
                organizationId, tenantContext.UserId, tenantContext.ScopeId,
                "role.updated", "Role", role.Id.ToString(),
                httpContext.Connection.RemoteIpAddress?.ToString(),
                httpContext.Request.Headers.UserAgent.ToString(),
                $"{{\"name\":\"{role.Name}\"}}",
                DateTimeOffset.UtcNow));
            await tx.CommitAsync(ct);

            return Results.Ok(new
            {
                role.Id,
                role.Name,
                role.Description,
                role.IsSystemRole,
                permissions = validKeys
            });
        }).RequirePermission(PermissionCatalog.RolesManage);

        group.MapDelete("/roles/{roleId:guid}", async (
            Guid organizationId,
            Guid roleId,
            ITenantContext tenantContext,
            AppDbContext db,
            IMessageBus bus,
            HttpContext httpContext,
            CancellationToken ct) =>
        {
            await using var tx = await db.Database.BeginTransactionAsync(ct);
            var role = await db.Roles.FirstOrDefaultAsync(r => r.TenantId == organizationId && r.Id == roleId, ct);
            if (role is null) return Results.NotFound();
            if (role.IsSystemRole)
                return Result.Failure(Error.Conflict("rbac.system_role_immutable", "System roles cannot be deleted.")).ToProblemResult(httpContext);

            role.DeletedAt = DateTimeOffset.UtcNow;
            role.UpdatedAt = DateTimeOffset.UtcNow;
            await db.SaveChangesAsync(ct);
            await bus.PublishAsync(new AuditLogIntegrationEvent(
                organizationId, tenantContext.UserId, tenantContext.ScopeId,
                "role.deleted", "Role", role.Id.ToString(),
                httpContext.Connection.RemoteIpAddress?.ToString(),
                httpContext.Request.Headers.UserAgent.ToString(),
                "{}",
                DateTimeOffset.UtcNow));
            await tx.CommitAsync(ct);
            return Results.NoContent();
        }).RequirePermission(PermissionCatalog.RolesManage);

        group.MapPut("/members/{membershipId:guid}/roles", async (
            Guid organizationId,
            Guid membershipId,
            AssignMemberRolesRequest req,
            ITenantContext tenantContext,
            AppDbContext db,
            IMessageBus bus,
            HttpContext httpContext,
            CancellationToken ct) =>
        {
            if (tenantContext.UserId is not { } actorUserId) return Results.Unauthorized();

            await using var tx = await db.Database.BeginTransactionAsync(ct);
            var membershipExists = await db.OrganizationMemberships
                .AnyAsync(m => m.TenantId == organizationId && m.Id == membershipId, ct);
            if (!membershipExists) return Results.NotFound();

            var requestedRoleIds = req.Assignments.Select(a => a.RoleId).Distinct().ToList();
            var targetRoles = await db.Roles.AsNoTracking()
                .Where(r => r.TenantId == organizationId && requestedRoleIds.Contains(r.Id))
                .ToListAsync(ct);

            if (targetRoles.Count != requestedRoleIds.Count)
                return Result.Failure(Error.Validation("rbac.invalid_role", "One or more roles do not exist in this organization.")).ToProblemResult(httpContext);

            // Anti-privilege-escalation check on every assigned role
            var targetRolePerms = await db.RolePermissions.AsNoTracking()
                .Where(rp => requestedRoleIds.Contains(rp.RoleId))
                .Select(rp => rp.PermissionKey)
                .Distinct()
                .ToListAsync(ct);

            var escalated = targetRolePerms.Where(p => !tenantContext.HasPermission(p)).ToList();
            if (escalated.Count > 0)
            {
                return Result.Failure(Error.Forbidden(
                    "rbac.privilege_escalation_denied",
                    $"Cannot assign roles with permissions you do not possess: {string.Join(", ", escalated)}"))
                    .ToProblemResult(httpContext);
            }

            // OrganizationOwner cannot be assigned to a sub-scope
            var ownerRole = await db.Roles.AsNoTracking()
                .FirstOrDefaultAsync(r => r.TenantId == organizationId && r.Name == "OrganizationOwner" && r.IsSystemRole, ct);
            if (ownerRole is not null && req.Assignments.Any(a => a.RoleId == ownerRole.Id && a.ScopeId is not null))
            {
                return Result.Failure(Error.Validation("rbac.owner_must_be_org_level", "OrganizationOwner must be assigned at the organization level (scopeId = null)."))
                    .ToProblemResult(httpContext);
            }

            // Last-owner protection
            if (ownerRole is not null)
            {
                var currentlyHasOwner = await db.MembershipRoles
                    .AnyAsync(mr => mr.TenantId == organizationId && mr.MembershipId == membershipId && mr.RoleId == ownerRole.Id && mr.ScopeId == null, ct);
                var willHaveOwner = req.Assignments.Any(a => a.RoleId == ownerRole.Id && a.ScopeId == null);

                if (currentlyHasOwner && !willHaveOwner)
                {
                    var otherOwners = await db.MembershipRoles
                        .CountAsync(mr => mr.TenantId == organizationId && mr.RoleId == ownerRole.Id && mr.ScopeId == null && mr.MembershipId != membershipId, ct);
                    if (otherOwners == 0)
                    {
                        return Result.Failure(Error.Conflict("rbac.last_owner_protected", "Cannot demote the last OrganizationOwner."))
                            .ToProblemResult(httpContext);
                    }
                }
            }

            var existingAssignments = await db.MembershipRoles
                .Where(mr => mr.TenantId == organizationId && mr.MembershipId == membershipId)
                .ToListAsync(ct);
            db.MembershipRoles.RemoveRange(existingAssignments);

            var newAssignments = req.Assignments.Select(a => new MembershipRole
            {
                TenantId = organizationId,
                MembershipId = membershipId,
                RoleId = a.RoleId,
                ScopeId = a.ScopeId,
                AssignedByUserId = actorUserId
            }).ToList();

            db.MembershipRoles.AddRange(newAssignments);
            await db.SaveChangesAsync(ct);

            await bus.PublishAsync(new AuditLogIntegrationEvent(
                organizationId, actorUserId, tenantContext.ScopeId,
                "membership.roles_updated", "OrganizationMembership", membershipId.ToString(),
                httpContext.Connection.RemoteIpAddress?.ToString(),
                httpContext.Request.Headers.UserAgent.ToString(),
                $"{{\"roleCount\":{newAssignments.Count}}}",
                DateTimeOffset.UtcNow));
            await tx.CommitAsync(ct);

            return Results.Ok(newAssignments.Select(a => new { a.Id, a.RoleId, a.ScopeId }));
        }).RequirePermission(PermissionCatalog.RolesAssign);
    }
}
