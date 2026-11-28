using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SaaS.Api.Infrastructure.Persistence;
using SaaS.Api.Infrastructure.Web;
using SaaS.Api.Modules.Auth.Contracts;
using SaaS.Api.Modules.Auth.Domain;
using SaaS.SharedKernel;

namespace SaaS.Api.Modules.Users.Endpoints;

public sealed record UpdateProfileRequest(
    string FirstName,
    string LastName,
    string? Phone,
    string? AvatarUrl,
    string? JobTitle,
    string? Department,
    string Timezone,
    string Language);

public sealed record ChangePasswordRequest(string CurrentPassword, string NewPassword);
public sealed record DeleteAccountRequest(string Password);

public static class UsersEndpoints
{
    public static void MapUsersEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/users/me")
            .WithTags("Users")
            .RequireAuthorization();

        group.MapGet("/", async (ITenantContext tenantContext, AppDbContext db, CancellationToken ct) =>
        {
            if (tenantContext.UserId is not { } userId) return Results.Unauthorized();

            var user = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == userId, ct);
            if (user is null) return Results.NotFound();

            var profile = await db.UserProfiles.AsNoTracking().FirstOrDefaultAsync(p => p.UserId == userId, ct);
            var mfaEnabled = await db.TwoFactorSecrets.AsNoTracking().AnyAsync(m => m.UserId == userId && m.IsEnabled, ct);

            return Results.Ok(new
            {
                id = user.Id,
                email = user.Email,
                status = user.Status.ToString(),
                emailVerified = user.EmailVerified,
                mfaEnabled,
                isPlatformAdmin = user.IsPlatformAdmin,
                platformRole = user.PlatformRole,
                profile
            });
        });

        group.MapPatch("/profile", async (
            UpdateProfileRequest req,
            ITenantContext tenantContext,
            AppDbContext db,
            CancellationToken ct) =>
        {
            if (tenantContext.UserId is not { } userId) return Results.Unauthorized();

            var profile = await db.UserProfiles.FirstOrDefaultAsync(p => p.UserId == userId, ct);
            if (profile is null) return Results.NotFound();

            profile.FirstName = req.FirstName.Trim();
            profile.LastName = req.LastName.Trim();
            profile.Phone = req.Phone?.Trim();
            profile.AvatarUrl = req.AvatarUrl?.Trim();
            profile.JobTitle = req.JobTitle?.Trim();
            profile.Department = req.Department?.Trim();
            profile.Timezone = string.IsNullOrWhiteSpace(req.Timezone) ? "UTC" : req.Timezone.Trim();
            profile.Language = string.IsNullOrWhiteSpace(req.Language) ? "en" : req.Language.Trim();
            profile.UpdatedAt = DateTimeOffset.UtcNow;
            await db.SaveChangesAsync(ct);

            return Results.Ok(profile);
        });

        group.MapPost("/change-password", async (
            ChangePasswordRequest req,
            ITenantContext tenantContext,
            IAuthPasswordService passwordService,
            HttpContext httpContext,
            CancellationToken ct) =>
        {
            if (tenantContext.UserId is not { } userId) return Results.Unauthorized();

            if (!await passwordService.VerifyPasswordAsync(userId, req.CurrentPassword, ct))
                return Result.Failure(Error.Unauthorized("auth.invalid_credentials", "Current password is incorrect.")).ToProblemResult(httpContext);

            if (string.IsNullOrWhiteSpace(req.NewPassword) || req.NewPassword.Length < 8)
                return Result.Failure(Error.Validation("auth.weak_password", "New password must be at least 8 characters.")).ToProblemResult(httpContext);

            await passwordService.ChangePasswordAsync(userId, req.NewPassword, ct);
            return Results.NoContent();
        });

        group.MapGet("/sessions", async (ITenantContext tenantContext, AppDbContext db, CancellationToken ct) =>
        {
            if (tenantContext.UserId is not { } userId) return Results.Unauthorized();

            var sessions = await db.UserSessions.AsNoTracking()
                .Where(s => s.UserId == userId && s.RevokedAt == null && s.ExpiresAt > DateTimeOffset.UtcNow)
                .OrderByDescending(s => s.LastSeenAt)
                .Select(s => new
                {
                    s.Id,
                    s.IpAddress,
                    s.UserAgent,
                    s.LastSeenAt,
                    s.ExpiresAt,
                    s.CreatedAt
                })
                .ToListAsync(ct);

            return Results.Ok(sessions);
        });

        group.MapDelete("/sessions/{sessionId:guid}", async (
            Guid sessionId,
            ITenantContext tenantContext,
            AppDbContext db,
            CancellationToken ct) =>
        {
            if (tenantContext.UserId is not { } userId) return Results.Unauthorized();

            var session = await db.UserSessions.FirstOrDefaultAsync(s => s.Id == sessionId && s.UserId == userId, ct);
            if (session is null) return Results.NotFound();

            var now = DateTimeOffset.UtcNow;
            session.RevokedAt = now;
            var tokens = await db.RefreshTokens.Where(rt => rt.SessionId == sessionId && rt.RevokedAt == null).ToListAsync(ct);
            foreach (var t in tokens) t.RevokedAt = now;

            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        });

        group.MapDelete("/sessions", async (ITenantContext tenantContext, AppDbContext db, CancellationToken ct) =>
        {
            if (tenantContext.UserId is not { } userId) return Results.Unauthorized();

            var now = DateTimeOffset.UtcNow;
            var sessions = await db.UserSessions.Where(s => s.UserId == userId && s.RevokedAt == null).ToListAsync(ct);
            foreach (var s in sessions) s.RevokedAt = now;
            var tokens = await db.RefreshTokens.Where(rt => rt.UserId == userId && rt.RevokedAt == null).ToListAsync(ct);
            foreach (var t in tokens) t.RevokedAt = now;

            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        });

        group.MapDelete("/", async (
            [FromBody] DeleteAccountRequest req,
            ITenantContext tenantContext,
            AppDbContext db,
            IAuthPasswordService passwordService,
            HttpContext httpContext,
            CancellationToken ct) =>
        {
            if (tenantContext.UserId is not { } userId) return Results.Unauthorized();

            var user = await db.Users.FirstOrDefaultAsync(u => u.Id == userId, ct);
            if (user is null) return Results.Unauthorized();

            if (!await passwordService.VerifyPasswordAsync(userId, req.Password, ct))
                return Result.Failure(Error.Unauthorized("auth.invalid_credentials", "Invalid password.")).ToProblemResult(httpContext);

            user.Status = UserStatus.PendingDeletion;
            user.DeletedAt = DateTimeOffset.UtcNow;
            user.UpdatedAt = DateTimeOffset.UtcNow;
            await db.SaveChangesAsync(ct);

            return Results.Accepted();
        });
    }
}
