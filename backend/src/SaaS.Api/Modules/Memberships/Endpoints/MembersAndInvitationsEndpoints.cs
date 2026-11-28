using Microsoft.EntityFrameworkCore;
using SaaS.Api.Infrastructure.Persistence;
using SaaS.Api.Infrastructure.Security;
using SaaS.Api.Infrastructure.Web;
using SaaS.Api.Modules.Memberships.Domain;
using SaaS.Api.Modules.RBAC.Domain;
using SaaS.Api.Modules.Usage.Contracts;
using SaaS.SharedKernel;
using Wolverine;

namespace SaaS.Api.Modules.Memberships.Endpoints;

public sealed record CreateInvitationRequest(string Email, Guid RoleId, Guid? ScopeId);
public sealed record InvitationTokenRequest(string Token);

public static class MembersAndInvitationsEndpoints
{
    public static void MapMembersAndInvitationsEndpoints(this IEndpointRouteBuilder app)
    {
        var orgGroup = app.MapGroup("/api/v1/organizations/{organizationId:guid}")
            .WithTags("Memberships")
            .RequireAuthorization();

        orgGroup.MapGet("/members", async (
            Guid organizationId,
            string? search,
            int page,
            int pageSize,
            AppDbContext db,
            CancellationToken ct) =>
        {
            page = Math.Max(1, page);
            pageSize = pageSize <= 0 ? 25 : Math.Min(100, pageSize);

            await using var tx = await db.Database.BeginTransactionAsync(ct);
            var query =
                from om in db.OrganizationMemberships.AsNoTracking()
                join u in db.Users.AsNoTracking() on om.UserId equals u.Id
                join p in db.UserProfiles.AsNoTracking() on u.Id equals p.UserId
                where om.TenantId == organizationId
                select new
                {
                    MembershipId = om.Id,
                    UserId = u.Id,
                    u.Email,
                    FullName = p.FirstName + " " + p.LastName,
                    Status = om.Status.ToString(),
                    om.JoinedAt
                };

            if (!string.IsNullOrWhiteSpace(search))
            {
                var term = search.Trim().ToLowerInvariant();
                query = query.Where(x => x.Email.ToLower().Contains(term) || x.FullName.ToLower().Contains(term));
            }

            var totalCount = await query.CountAsync(ct);
            var items = await query.OrderBy(x => x.FullName)
                .Skip((page - 1) * pageSize)
                .Take(pageSize)
                .ToListAsync(ct);

            var membershipIds = items.Select(i => i.MembershipId).ToList();
            var roleAssignments = await (
                from mr in db.MembershipRoles.AsNoTracking()
                join r in db.Roles.AsNoTracking() on mr.RoleId equals r.Id
                where mr.TenantId == organizationId && membershipIds.Contains(mr.MembershipId)
                select new { mr.MembershipId, mr.RoleId, RoleName = r.Name, mr.ScopeId }
            ).ToListAsync(ct);
            await tx.CommitAsync(ct);

            var roleLookup = roleAssignments.GroupBy(x => x.MembershipId)
                .ToDictionary(g => g.Key, g => g.Select(x => new { x.RoleId, x.RoleName, x.ScopeId }).ToList());

            var mapped = items.Select(i => new
            {
                i.MembershipId,
                i.UserId,
                i.Email,
                i.FullName,
                i.Status,
                i.JoinedAt,
                roles = roleLookup.GetValueOrDefault(i.MembershipId, [])
            }).ToList();

            return Results.Ok(new PagedResponse<object>(mapped, page, pageSize, totalCount));
        }).RequirePermission(PermissionCatalog.MembersRead);

        orgGroup.MapDelete("/members/{membershipId:guid}", async (
            Guid organizationId,
            Guid membershipId,
            ITenantContext tenantContext,
            AppDbContext db,
            IMessageBus bus,
            HttpContext httpContext,
            CancellationToken ct) =>
        {
            await using var tx = await db.Database.BeginTransactionAsync(ct);
            var membership = await db.OrganizationMemberships
                .FirstOrDefaultAsync(m => m.TenantId == organizationId && m.Id == membershipId, ct);
            if (membership is null) return Results.NotFound();

            var ownerRole = await db.Roles.AsNoTracking()
                .FirstOrDefaultAsync(r => r.TenantId == organizationId && r.Name == "OrganizationOwner" && r.IsSystemRole, ct);
            if (ownerRole is not null)
            {
                var isOwner = await db.MembershipRoles.AnyAsync(
                    mr => mr.TenantId == organizationId && mr.MembershipId == membershipId && mr.RoleId == ownerRole.Id && mr.ScopeId == null, ct);
                if (isOwner)
                {
                    var otherOwners = await db.MembershipRoles.CountAsync(
                        mr => mr.TenantId == organizationId && mr.RoleId == ownerRole.Id && mr.ScopeId == null && mr.MembershipId != membershipId, ct);
                    if (otherOwners == 0)
                    {
                        return Result.Failure(Error.Conflict("rbac.last_owner_protected", "Cannot remove the last OrganizationOwner."))
                            .ToProblemResult(httpContext);
                    }
                }
            }

            membership.DeletedAt = DateTimeOffset.UtcNow;
            membership.UpdatedAt = DateTimeOffset.UtcNow;
            var roles = await db.MembershipRoles.Where(mr => mr.TenantId == organizationId && mr.MembershipId == membershipId).ToListAsync(ct);
            db.MembershipRoles.RemoveRange(roles);

            await db.SaveChangesAsync(ct);
            await bus.PublishAsync(new AuditLogIntegrationEvent(
                organizationId, tenantContext.UserId, tenantContext.ScopeId,
                "membership.removed", "OrganizationMembership", membership.Id.ToString(),
                httpContext.Connection.RemoteIpAddress?.ToString(),
                httpContext.Request.Headers.UserAgent.ToString(),
                $"{{\"removedUserId\":\"{membership.UserId}\"}}",
                DateTimeOffset.UtcNow));
            await tx.CommitAsync(ct);

            return Results.NoContent();
        }).RequirePermission(PermissionCatalog.MembersRemove);

        orgGroup.MapGet("/invitations", async (
            Guid organizationId,
            string? status,
            int page,
            int pageSize,
            AppDbContext db,
            CancellationToken ct) =>
        {
            page = Math.Max(1, page);
            pageSize = pageSize <= 0 ? 25 : Math.Min(100, pageSize);

            await using var tx = await db.Database.BeginTransactionAsync(ct);
            var query = db.Invitations.AsNoTracking().Where(i => i.TenantId == organizationId);
            if (!string.IsNullOrWhiteSpace(status) && Enum.TryParse<InvitationStatus>(status, true, out var parsedStatus))
                query = query.Where(i => i.Status == parsedStatus);

            var totalCount = await query.CountAsync(ct);
            var items = await query.OrderByDescending(i => i.CreatedAt)
                .Skip((page - 1) * pageSize)
                .Take(pageSize)
                .Select(i => new
                {
                    i.Id,
                    i.Email,
                    i.RoleId,
                    i.ScopeId,
                    Status = i.Status.ToString(),
                    i.ExpiresAt,
                    i.AcceptedAt,
                    i.CreatedAt
                })
                .ToListAsync(ct);
            await tx.CommitAsync(ct);

            return Results.Ok(new PagedResponse<object>(items, page, pageSize, totalCount));
        }).RequirePermission(PermissionCatalog.InvitationsRead);

        orgGroup.MapPost("/invitations", async (
            Guid organizationId,
            CreateInvitationRequest req,
            ITenantContext tenantContext,
            AppDbContext db,
            IQuotaService quotaService,
            IMessageBus bus,
            IConfiguration config,
            HttpContext httpContext,
            CancellationToken ct) =>
        {
            if (tenantContext.UserId is not { } actorUserId) return Results.Unauthorized();
            if (string.IsNullOrWhiteSpace(req.Email))
                return Result.Failure(Error.Validation("invitation.invalid_email", "Email is required.")).ToProblemResult(httpContext);

            await using var tx = await db.Database.BeginTransactionAsync(ct);
            var quotaResult = await quotaService.TryConsumeAsync(organizationId, "users", 1, req.Email, ct);
            if (quotaResult.IsFailure)
            {
                await tx.RollbackAsync(ct);
                return Results.Problem(
                    type: "https://tools.ietf.org/html/rfc9457",
                    title: "Quota Exceeded",
                    statusCode: StatusCodes.Status402PaymentRequired,
                    detail: quotaResult.Error.Message,
                    extensions: new Dictionary<string, object?> { ["errorCode"] = quotaResult.Error.Code });
            }

            var rolePerms = await db.RolePermissions.AsNoTracking()
                .Where(rp => rp.TenantId == organizationId && rp.RoleId == req.RoleId)
                .Select(rp => rp.PermissionKey)
                .ToListAsync(ct);

            if (rolePerms.Any(p => !tenantContext.HasPermission(p)))
            {
                return Result.Failure(Error.Forbidden("rbac.privilege_escalation_denied", "Cannot invite with a role containing permissions you do not possess."))
                    .ToProblemResult(httpContext);
            }

            var normalized = req.Email.Trim().ToUpperInvariant();
            var alreadyPending = await db.Invitations.AnyAsync(
                i => i.TenantId == organizationId && i.NormalizedEmail == normalized && i.Status == InvitationStatus.Pending, ct);
            if (alreadyPending)
                return Result.Failure(Error.Conflict("invitation.already_pending", "A pending invitation already exists for this email.")).ToProblemResult(httpContext);

            var rawToken = CryptoTokens.GenerateOpaqueToken(32);
            var invitation = new Invitation
            {
                TenantId = organizationId,
                Email = req.Email.Trim(),
                NormalizedEmail = normalized,
                RoleId = req.RoleId,
                ScopeId = req.ScopeId,
                TokenHash = CryptoTokens.HashToken(rawToken),
                Status = InvitationStatus.Pending,
                InvitedByUserId = actorUserId,
                ExpiresAt = DateTimeOffset.UtcNow.AddDays(7)
            };

            db.Invitations.Add(invitation);
            await db.SaveChangesAsync(ct);

            var frontendUrl = config["FrontendUrl"] ?? "http://localhost:3000";
            var acceptLink = $"{frontendUrl}/invitations/accept?token={Uri.EscapeDataString(rawToken)}";

            await bus.PublishAsync(new SendEmailIntegrationEvent(
                invitation.Email,
                "You've been invited to VibeKernl",
                $"<p>You have been invited to join an organization. <a href=\"{acceptLink}\">Accept invitation</a></p>",
                $"Accept invitation: {acceptLink}"));

            await bus.PublishAsync(new AuditLogIntegrationEvent(
                organizationId, actorUserId, req.ScopeId,
                "invitation.created", "Invitation", invitation.Id.ToString(),
                httpContext.Connection.RemoteIpAddress?.ToString(),
                httpContext.Request.Headers.UserAgent.ToString(),
                $"{{\"email\":\"{invitation.Email}\"}}",
                DateTimeOffset.UtcNow));

            await tx.CommitAsync(ct);

            return Results.Created($"/api/v1/organizations/{organizationId}/invitations/{invitation.Id}", new
            {
                invitation.Id,
                invitation.Email,
                invitation.RoleId,
                invitation.ScopeId,
                Status = invitation.Status.ToString(),
                invitation.ExpiresAt
            });
        }).RequirePermission(PermissionCatalog.InvitationsCreate);

        orgGroup.MapDelete("/invitations/{invitationId:guid}", async (
            Guid organizationId,
            Guid invitationId,
            ITenantContext tenantContext,
            AppDbContext db,
            IMessageBus bus,
            HttpContext httpContext,
            CancellationToken ct) =>
        {
            await using var tx = await db.Database.BeginTransactionAsync(ct);
            var inv = await db.Invitations.FirstOrDefaultAsync(i => i.TenantId == organizationId && i.Id == invitationId, ct);
            if (inv is null) return Results.NotFound();

            inv.Status = InvitationStatus.Cancelled;
            inv.UpdatedAt = DateTimeOffset.UtcNow;
            await db.SaveChangesAsync(ct);

            await bus.PublishAsync(new AuditLogIntegrationEvent(
                organizationId, tenantContext.UserId, inv.ScopeId,
                "invitation.cancelled", "Invitation", inv.Id.ToString(),
                httpContext.Connection.RemoteIpAddress?.ToString(),
                httpContext.Request.Headers.UserAgent.ToString(),
                "{}",
                DateTimeOffset.UtcNow));
            await tx.CommitAsync(ct);

            return Results.NoContent();
        }).RequirePermission(PermissionCatalog.InvitationsRevoke);

        // User-facing Invitation Accept / Reject (with replay & email mismatch protection)
        app.MapPost("/api/v1/invitations/accept", async (
            InvitationTokenRequest req,
            TenantContext tenantContext,
            AppDbContext db,
            IMessageBus bus,
            HttpContext httpContext,
            CancellationToken ct) =>
        {
            if (tenantContext.UserId is not { } userId) return Results.Unauthorized();
            if (string.IsNullOrWhiteSpace(req.Token))
                return Result.Failure(Error.Validation("invitation.invalid_or_expired", "Invitation token is required.")).ToProblemResult(httpContext);

            var hash = CryptoTokens.HashToken(req.Token);
            tenantContext.EnableBypassRls();
            await using var tx = await db.Database.BeginTransactionAsync(ct);
            try
            {
                var user = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == userId, ct);
                var inv = await db.Invitations.FirstOrDefaultAsync(i => i.TokenHash == hash, ct);
                if (user is null || inv is null)
                {
                    await tx.RollbackAsync(ct);
                    return Result.Failure(Error.Validation("invitation.invalid_or_expired", "Invitation is invalid or expired."))
                        .ToProblemResult(httpContext);
                }

                if (inv.Status != InvitationStatus.Pending)
                {
                    await tx.RollbackAsync(ct);
                    return Result.Failure(Error.Conflict("invitation.already_used", $"Invitation has already been {inv.Status}."))
                        .ToProblemResult(httpContext);
                }

                if (inv.ExpiresAt < DateTimeOffset.UtcNow)
                {
                    inv.Status = InvitationStatus.Expired;
                    await db.SaveChangesAsync(ct);
                    await tx.CommitAsync(ct);
                    return Result.Failure(Error.Validation("invitation.invalid_or_expired", "Invitation has expired."))
                        .ToProblemResult(httpContext);
                }

                if (!string.Equals(user.NormalizedEmail, inv.NormalizedEmail, StringComparison.Ordinal))
                {
                    await tx.RollbackAsync(ct);
                    return Result.Failure(Error.Forbidden("invitation.email_mismatch", "This invitation was issued to a different email address."))
                        .ToProblemResult(httpContext);
                }

                var membership = await db.OrganizationMemberships
                    .FirstOrDefaultAsync(m => m.TenantId == inv.TenantId && m.UserId == userId, ct);
                if (membership is null)
                {
                    membership = new OrganizationMembership
                    {
                        TenantId = inv.TenantId,
                        UserId = userId,
                        Status = MembershipStatus.Active
                    };
                    db.OrganizationMemberships.Add(membership);
                }

                db.MembershipRoles.Add(new MembershipRole
                {
                    TenantId = inv.TenantId,
                    MembershipId = membership.Id,
                    RoleId = inv.RoleId,
                    ScopeId = inv.ScopeId,
                    AssignedByUserId = inv.InvitedByUserId
                });

                inv.Status = InvitationStatus.Accepted;
                inv.AcceptedAt = DateTimeOffset.UtcNow;
                inv.UpdatedAt = DateTimeOffset.UtcNow;

                await db.SaveChangesAsync(ct);
                await bus.PublishAsync(new AuditLogIntegrationEvent(
                    inv.TenantId, userId, inv.ScopeId,
                    "invitation.accepted", "Invitation", inv.Id.ToString(),
                    httpContext.Connection.RemoteIpAddress?.ToString(),
                    httpContext.Request.Headers.UserAgent.ToString(),
                    "{}",
                    DateTimeOffset.UtcNow));

                await tx.CommitAsync(ct);
                return Results.Ok(new { organizationId = inv.TenantId, membershipId = membership.Id });
            }
            finally
            {
                tenantContext.ClearBypassRls();
            }
        }).WithTags("Memberships").RequireAuthorization();

        app.MapPost("/api/v1/invitations/reject", async (
            InvitationTokenRequest req,
            TenantContext tenantContext,
            AppDbContext db,
            HttpContext httpContext,
            CancellationToken ct) =>
        {
            if (tenantContext.UserId is not { } userId) return Results.Unauthorized();
            var hash = CryptoTokens.HashToken(req.Token);

            tenantContext.EnableBypassRls();
            await using var tx = await db.Database.BeginTransactionAsync(ct);
            try
            {
                var user = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == userId, ct);
                var inv = await db.Invitations.FirstOrDefaultAsync(i => i.TokenHash == hash, ct);
                if (user is null || inv is null || inv.Status != InvitationStatus.Pending)
                {
                    await tx.RollbackAsync(ct);
                    return Result.Failure(Error.Validation("invitation.invalid_or_expired", "Invitation is invalid or no longer pending."))
                        .ToProblemResult(httpContext);
                }

                if (!string.Equals(user.NormalizedEmail, inv.NormalizedEmail, StringComparison.Ordinal))
                {
                    await tx.RollbackAsync(ct);
                    return Result.Failure(Error.Forbidden("invitation.email_mismatch", "This invitation was issued to a different email address."))
                        .ToProblemResult(httpContext);
                }

                inv.Status = InvitationStatus.Rejected;
                inv.UpdatedAt = DateTimeOffset.UtcNow;
                await db.SaveChangesAsync(ct);
                await tx.CommitAsync(ct);
                return Results.Ok(new { rejected = true });
            }
            finally
            {
                tenantContext.ClearBypassRls();
            }
        }).WithTags("Memberships").RequireAuthorization();
    }
}
