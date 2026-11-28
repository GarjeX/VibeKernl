using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using SaaS.Api.Infrastructure.Persistence;
using SaaS.Api.Modules.Auth.Domain;
using SaaS.Api.Modules.Memberships.Domain;
using SaaS.Api.Modules.Organizations.Domain;
using SaaS.SharedKernel;

namespace SaaS.Api.Infrastructure.Security;

/// <summary>
/// Implements the 7-step Tenant Resolution Pipeline:
/// 1. Authenticate actor (JWT sub claim)
/// 2. Resolve target organizationId from route (never blind X-Tenant-Id)
/// 3. Validate user.Status == Active
/// 4. Validate organization.Status == Active (block mutations if Suspended)
/// 5. Validate active organization_membership for (userId, organizationId)
/// 6. Compute effective permissions for (membership, optional scopeId)
/// 7. Bind ITenantContext
/// </summary>
public sealed class TenantResolutionMiddleware(RequestDelegate next)
{
    public async Task InvokeAsync(
        HttpContext context,
        TenantContext tenantContext,
        AppDbContext db)
    {
        if (context.User.Identity?.IsAuthenticated == true)
        {
            var sub = context.User.FindFirstValue(ClaimTypes.NameIdentifier)
                      ?? context.User.FindFirstValue("sub");

            if (Guid.TryParse(sub, out var userId))
            {
                tenantContext.SetUser(userId);
            }
        }

        if (context.Request.RouteValues.TryGetValue("organizationId", out var orgRaw) &&
            Guid.TryParse(orgRaw?.ToString(), out var organizationId))
        {
            if (tenantContext.UserId is not { } userId)
            {
                context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                return;
            }

            Guid? scopeId = null;
            if (context.Request.Query.TryGetValue("scopeId", out var scopeQuery) &&
                Guid.TryParse(scopeQuery.FirstOrDefault(), out var parsedScope))
            {
                scopeId = parsedScope;
            }
            else if (context.Request.RouteValues.TryGetValue("scopeId", out var scopeRoute) &&
                     Guid.TryParse(scopeRoute?.ToString(), out var parsedRouteScope))
            {
                scopeId = parsedRouteScope;
            }

            // Use explicit bypass transaction for membership + org status verification
            tenantContext.EnableBypassRls();
            await using var tx = await db.Database.BeginTransactionAsync(context.RequestAborted);
            try
            {
                var user = await db.Users.AsNoTracking()
                    .Where(u => u.Id == userId)
                    .Select(u => new { u.Id, u.Status })
                    .FirstOrDefaultAsync(context.RequestAborted);

                if (user is null || user.Status != UserStatus.Active)
                {
                    await tx.RollbackAsync(context.RequestAborted);
                    await WriteProblemAsync(context, 403, "auth.user_inactive", "User account is not active.");
                    return;
                }

                var org = await db.Organizations.AsNoTracking()
                    .Where(o => o.Id == organizationId)
                    .Select(o => new { o.Id, o.Status })
                    .FirstOrDefaultAsync(context.RequestAborted);

                if (org is null)
                {
                    await tx.RollbackAsync(context.RequestAborted);
                    await WriteProblemAsync(context, 403, "tenant.membership_not_found", "Organization access denied.");
                    return;
                }

                var membership = await db.OrganizationMemberships.AsNoTracking()
                    .Where(m => m.TenantId == organizationId && m.UserId == userId && m.Status == MembershipStatus.Active)
                    .Select(m => new { m.Id })
                    .FirstOrDefaultAsync(context.RequestAborted);

                if (membership is null)
                {
                    await tx.RollbackAsync(context.RequestAborted);
                    await WriteProblemAsync(context, 403, "tenant.membership_not_found", "Active organization membership not found.");
                    return;
                }

                var isSuspended = org.Status == OrganizationStatus.Suspended;

                // Compute effective permissions for (membership, optional scopeId)
                var allowedScopeIds = new HashSet<Guid>();
                if (scopeId is { } targetScopeId)
                {
                    var targetScope = await db.TenantScopes.AsNoTracking()
                        .Where(s => s.TenantId == organizationId && s.Id == targetScopeId)
                        .Select(s => new { s.Path })
                        .FirstOrDefaultAsync(context.RequestAborted);

                    if (targetScope is not null)
                    {
                        var ancestorIds = await db.TenantScopes.AsNoTracking()
                            .Where(s => s.TenantId == organizationId && targetScope.Path.StartsWith(s.Path))
                            .Select(s => s.Id)
                            .ToListAsync(context.RequestAborted);

                        foreach (var aid in ancestorIds)
                            allowedScopeIds.Add(aid);
                    }
                }

                var permissionKeys = await (
                    from mr in db.MembershipRoles.AsNoTracking()
                    join rp in db.RolePermissions.AsNoTracking() on mr.RoleId equals rp.RoleId
                    where mr.TenantId == organizationId
                          && mr.MembershipId == membership.Id
                          && (mr.ScopeId == null || allowedScopeIds.Contains(mr.ScopeId.Value))
                    select rp.PermissionKey
                ).Distinct().ToListAsync(context.RequestAborted);

                await tx.CommitAsync(context.RequestAborted);
                tenantContext.ClearBypassRls();

                tenantContext.SetTenant(
                    organizationId,
                    membership.Id,
                    scopeId,
                    isSuspended,
                    new HashSet<string>(permissionKeys, StringComparer.OrdinalIgnoreCase));

                if (isSuspended && !HttpMethods.IsGet(context.Request.Method) && !HttpMethods.IsHead(context.Request.Method))
                {
                    await WriteProblemAsync(context, 403, "org.suspended", "Organization is suspended; mutating operations are blocked.");
                    return;
                }
            }
            catch
            {
                tenantContext.ClearBypassRls();
                throw;
            }
        }

        await next(context);
    }

    private static async Task WriteProblemAsync(HttpContext context, int status, string errorCode, string detail)
    {
        context.Response.StatusCode = status;
        await context.Response.WriteAsJsonAsync(new
        {
            type = "https://tools.ietf.org/html/rfc9457",
            title = "Forbidden",
            status,
            detail,
            errorCode
        });
    }
}
