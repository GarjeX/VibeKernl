using System.Text.Json;
using FluentValidation;
using Microsoft.EntityFrameworkCore;
using SaaS.Api.Infrastructure.Persistence;
using SaaS.Api.Infrastructure.Web;
using SaaS.Api.Modules.Auth.Domain;
using SaaS.Api.Modules.Auth.Infrastructure;
using SaaS.Api.Modules.Users.Domain;
using SaaS.SharedKernel;
using Wolverine;

namespace SaaS.Api.Modules.Auth.Endpoints;

public sealed record SignupRequest(string Email, string Password, string FirstName, string LastName);
public sealed record VerifyEmailRequest(string Token);
public sealed record LoginRequest(string Email, string Password);
public sealed record MfaChallengeRequest(string MfaChallengeToken, string Code);
public sealed record ForgotPasswordRequest(string Email);
public sealed record ResetPasswordRequest(string Token, string NewPassword);
public sealed record MfaCodeRequest(string Code);
public sealed record MfaDisableRequest(string Password, string Code);

public sealed class SignupValidator : AbstractValidator<SignupRequest>
{
    public SignupValidator()
    {
        RuleFor(x => x.Email).NotEmpty().EmailAddress().MaximumLength(320);
        RuleFor(x => x.Password).NotEmpty().MinimumLength(8).MaximumLength(128);
        RuleFor(x => x.FirstName).NotEmpty().MaximumLength(100);
        RuleFor(x => x.LastName).NotEmpty().MaximumLength(100);
    }
}

public static class AuthEndpoints
{
    private const string RefreshCookieName = "refresh_token";
    private const int MaxFailedAttempts = 5;

    public static void MapAuthEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/auth")
            .WithTags("Auth")
            .RequireRateLimiting("auth-ip");

        group.MapPost("/signup", async (
            SignupRequest req,
            IValidator<SignupRequest> validator,
            AppDbContext db,
            TokenService tokenService,
            IMessageBus bus,
            IConfiguration config,
            HttpContext httpContext,
            CancellationToken ct) =>
        {
            var validation = await validator.ValidateAsync(req, ct);
            if (!validation.IsValid)
                return validation.ToValidationProblem(httpContext);

            var normalized = req.Email.Trim().ToUpperInvariant();
            var exists = await db.Users.AnyAsync(u => u.NormalizedEmail == normalized, ct);
            if (exists)
            {
                return Result.Failure(Error.Conflict("auth.email_exists", "An account with this email already exists."))
                    .ToProblemResult(httpContext);
            }

            var user = new User
            {
                Email = req.Email.Trim(),
                NormalizedEmail = normalized,
                EmailVerified = false,
                Status = UserStatus.Active
            };
            user.PasswordHash = tokenService.HashPassword(user, req.Password);

            var profile = new UserProfile
            {
                UserId = user.Id,
                FirstName = req.FirstName.Trim(),
                LastName = req.LastName.Trim()
            };

            var rawToken = TokenService.GenerateOpaqueToken();
            var verification = new VerificationToken
            {
                UserId = user.Id,
                Purpose = VerificationPurpose.EmailVerification,
                TokenHash = TokenService.HashToken(rawToken),
                ExpiresAt = DateTimeOffset.UtcNow.AddHours(24)
            };

            var frontendUrl = config["FrontendUrl"] ?? "http://localhost:3000";
            var verifyLink = $"{frontendUrl}/verify-email?token={Uri.EscapeDataString(rawToken)}";

            await using var tx = await db.Database.BeginTransactionAsync(ct);
            db.Users.Add(user);
            db.UserProfiles.Add(profile);
            db.VerificationTokens.Add(verification);
            await db.SaveChangesAsync(ct);

            await bus.PublishAsync(new SendEmailIntegrationEvent(
                user.Email,
                "Verify your VibeKernl account",
                $"<p>Welcome! <a href=\"{verifyLink}\">Verify your email</a></p>",
                $"Verify your email: {verifyLink}"));

            await tx.CommitAsync(ct);

            return Results.Created($"/api/v1/users/me", new
            {
                userId = user.Id,
                email = user.Email,
                verificationRequired = true
            });
        });

        group.MapPost("/verify-email", async (
            VerifyEmailRequest req,
            AppDbContext db,
            HttpContext httpContext,
            CancellationToken ct) =>
        {
            if (string.IsNullOrWhiteSpace(req.Token))
                return Result.Failure(Error.Validation("auth.invalid_token", "Verification token is required.")).ToProblemResult(httpContext);

            var hash = TokenService.HashToken(req.Token);
            var tokenRow = await db.VerificationTokens
                .FirstOrDefaultAsync(t => t.TokenHash == hash && t.Purpose == VerificationPurpose.EmailVerification, ct);

            if (tokenRow is null || tokenRow.ConsumedAt is not null || tokenRow.ExpiresAt < DateTimeOffset.UtcNow)
            {
                return Result.Failure(Error.Validation("auth.invalid_or_expired_token", "Verification token is invalid or expired."))
                    .ToProblemResult(httpContext);
            }

            var user = await db.Users.FirstOrDefaultAsync(u => u.Id == tokenRow.UserId, ct);
            if (user is null)
                return Result.Failure(Error.NotFound("auth.user_not_found", "User not found.")).ToProblemResult(httpContext);

            tokenRow.ConsumedAt = DateTimeOffset.UtcNow;
            user.EmailVerified = true;
            user.UpdatedAt = DateTimeOffset.UtcNow;
            await db.SaveChangesAsync(ct);

            return Results.Ok(new { verified = true });
        });

        group.MapPost("/login", async (
            LoginRequest req,
            AppDbContext db,
            TokenService tokenService,
            JwtOptions jwtOptions,
            HttpContext httpContext,
            CancellationToken ct) =>
        {
            var normalized = req.Email.Trim().ToUpperInvariant();
            var ip = httpContext.Connection.RemoteIpAddress?.ToString();
            var user = await db.Users.FirstOrDefaultAsync(u => u.NormalizedEmail == normalized, ct);

            if (user is null)
            {
                db.LoginAttempts.Add(new LoginAttempt { EmailAttempted = req.Email, IpAddress = ip, Succeeded = false, FailureReason = "UserNotFound" });
                await db.SaveChangesAsync(ct);
                return Result.Failure(Error.Unauthorized("auth.invalid_credentials", "Invalid email or password.")).ToProblemResult(httpContext);
            }

            if (user.LockoutEndUtc is { } lockout && lockout > DateTimeOffset.UtcNow)
            {
                db.LoginAttempts.Add(new LoginAttempt { UserId = user.Id, EmailAttempted = req.Email, IpAddress = ip, Succeeded = false, FailureReason = "LockedOut" });
                await db.SaveChangesAsync(ct);
                return Results.Problem(
                    type: "https://tools.ietf.org/html/rfc9457",
                    title: "Locked",
                    statusCode: 423,
                    detail: "Account is temporarily locked due to multiple failed login attempts.",
                    extensions: new Dictionary<string, object?> { ["errorCode"] = "auth.account_locked" });
            }

            if (!tokenService.VerifyPassword(user, req.Password))
            {
                user.FailedLoginCount++;
                if (user.FailedLoginCount >= MaxFailedAttempts)
                {
                    user.LockoutEndUtc = DateTimeOffset.UtcNow.AddMinutes(15);
                }
                db.LoginAttempts.Add(new LoginAttempt { UserId = user.Id, EmailAttempted = req.Email, IpAddress = ip, Succeeded = false, FailureReason = "InvalidPassword" });
                await db.SaveChangesAsync(ct);
                return Result.Failure(Error.Unauthorized("auth.invalid_credentials", "Invalid email or password.")).ToProblemResult(httpContext);
            }

            if (!user.EmailVerified)
            {
                return Result.Failure(Error.Forbidden("auth.email_not_verified", "Please verify your email address before signing in.")).ToProblemResult(httpContext);
            }

            if (user.Status != UserStatus.Active)
            {
                return Result.Failure(Error.Forbidden("auth.user_inactive", "Account is not active.")).ToProblemResult(httpContext);
            }

            user.FailedLoginCount = 0;
            user.LockoutEndUtc = null;

            var mfa = await db.TwoFactorSecrets.AsNoTracking().FirstOrDefaultAsync(x => x.UserId == user.Id, ct);
            if (mfa is { IsEnabled: true })
            {
                await db.SaveChangesAsync(ct);
                return Results.Ok(new
                {
                    accessToken = (string?)null,
                    expiresIn = 0,
                    mfaRequired = true,
                    mfaChallengeToken = tokenService.CreateMfaChallengeToken(user.Id),
                    user = new { id = user.Id, email = user.Email }
                });
            }

            var (accessToken, expiresIn) = await IssueSessionAndTokensAsync(db, tokenService, jwtOptions, user, httpContext, ct);
            return Results.Ok(new
            {
                accessToken,
                expiresIn,
                mfaRequired = false,
                mfaChallengeToken = (string?)null,
                user = new { id = user.Id, email = user.Email, isPlatformAdmin = user.IsPlatformAdmin, platformRole = user.PlatformRole }
            });
        });

        group.MapPost("/mfa/challenge", async (
            MfaChallengeRequest req,
            AppDbContext db,
            TokenService tokenService,
            JwtOptions jwtOptions,
            HttpContext httpContext,
            CancellationToken ct) =>
        {
            var userId = tokenService.ValidateMfaChallengeToken(req.MfaChallengeToken);
            if (userId is null)
                return Result.Failure(Error.Unauthorized("auth.invalid_mfa_token", "Invalid or expired MFA challenge token.")).ToProblemResult(httpContext);

            var user = await db.Users.FirstOrDefaultAsync(u => u.Id == userId, ct);
            var mfa = await db.TwoFactorSecrets.FirstOrDefaultAsync(m => m.UserId == userId && m.IsEnabled, ct);
            if (user is null || mfa is null)
                return Result.Failure(Error.Unauthorized("auth.invalid_mfa_token", "MFA is not configured.")).ToProblemResult(httpContext);

            var verified = TokenService.VerifyTotpCode(mfa.EncryptedTotpSecret, req.Code);
            if (!verified)
            {
                var backupHashes = JsonSerializer.Deserialize<List<string>>(mfa.BackupCodesHashesJson) ?? [];
                var codeHash = TokenService.HashToken(req.Code.Trim());
                if (backupHashes.Remove(codeHash))
                {
                    mfa.BackupCodesHashesJson = JsonSerializer.Serialize(backupHashes);
                    verified = true;
                }
            }

            if (!verified)
                return Result.Failure(Error.Unauthorized("auth.invalid_mfa_code", "Invalid MFA verification code.")).ToProblemResult(httpContext);

            var (accessToken, expiresIn) = await IssueSessionAndTokensAsync(db, tokenService, jwtOptions, user, httpContext, ct);
            return Results.Ok(new
            {
                accessToken,
                expiresIn,
                user = new { id = user.Id, email = user.Email, isPlatformAdmin = user.IsPlatformAdmin, platformRole = user.PlatformRole }
            });
        });

        group.MapPost("/refresh", async (
            AppDbContext db,
            TokenService tokenService,
            JwtOptions jwtOptions,
            HttpContext httpContext,
            CancellationToken ct) =>
        {
            if (!httpContext.Request.Cookies.TryGetValue(RefreshCookieName, out var rawRefresh) ||
                string.IsNullOrWhiteSpace(rawRefresh))
            {
                return Result.Failure(Error.Unauthorized("auth.missing_refresh_token", "Refresh token cookie is missing.")).ToProblemResult(httpContext);
            }

            var hash = TokenService.HashToken(rawRefresh);
            var existing = await db.RefreshTokens.FirstOrDefaultAsync(rt => rt.TokenHash == hash, ct);
            if (existing is null)
                return Result.Failure(Error.Unauthorized("auth.invalid_refresh_token", "Invalid refresh token.")).ToProblemResult(httpContext);

            // Reuse detection: if token was already revoked or replaced, revoke the entire token family
            if (existing.RevokedAt is not null || existing.ReplacedByTokenId is not null)
            {
                var familyTokens = await db.RefreshTokens
                    .Where(rt => rt.TokenFamilyId == existing.TokenFamilyId && rt.RevokedAt == null)
                    .ToListAsync(ct);
                var now = DateTimeOffset.UtcNow;
                foreach (var ft in familyTokens)
                    ft.RevokedAt = now;

                var familySessions = await db.UserSessions
                    .Where(s => s.TokenFamilyId == existing.TokenFamilyId && s.RevokedAt == null)
                    .ToListAsync(ct);
                foreach (var fs in familySessions)
                    fs.RevokedAt = now;

                await db.SaveChangesAsync(ct);
                ClearRefreshCookie(httpContext);

                return Result.Failure(Error.Unauthorized("auth.token_reuse_detected", "Refresh token reuse detected. Session family revoked."))
                    .ToProblemResult(httpContext);
            }

            if (existing.ExpiresAt < DateTimeOffset.UtcNow)
                return Result.Failure(Error.Unauthorized("auth.refresh_token_expired", "Refresh token has expired.")).ToProblemResult(httpContext);

            var user = await db.Users.FirstOrDefaultAsync(u => u.Id == existing.UserId && u.Status == UserStatus.Active, ct);
            var session = await db.UserSessions.FirstOrDefaultAsync(s => s.Id == existing.SessionId && s.RevokedAt == null, ct);
            if (user is null || session is null)
                return Result.Failure(Error.Unauthorized("auth.session_revoked", "Session is no longer active.")).ToProblemResult(httpContext);

            var newRawRefresh = TokenService.GenerateOpaqueToken(48);
            var newToken = new RefreshToken
            {
                SessionId = session.Id,
                UserId = user.Id,
                TokenFamilyId = existing.TokenFamilyId,
                TokenHash = TokenService.HashToken(newRawRefresh),
                ExpiresAt = DateTimeOffset.UtcNow.AddDays(jwtOptions.RefreshTokenDays)
            };

            existing.RevokedAt = DateTimeOffset.UtcNow;
            existing.ReplacedByTokenId = newToken.Id;
            session.LastSeenAt = DateTimeOffset.UtcNow;

            db.RefreshTokens.Add(newToken);
            await db.SaveChangesAsync(ct);

            SetRefreshCookie(httpContext, newRawRefresh, newToken.ExpiresAt);
            var accessToken = tokenService.CreateAccessToken(user);

            return Results.Ok(new
            {
                accessToken,
                expiresIn = jwtOptions.AccessTokenMinutes * 60
            });
        });

        group.MapPost("/logout", async (
            AppDbContext db,
            HttpContext httpContext,
            CancellationToken ct) =>
        {
            if (httpContext.Request.Cookies.TryGetValue(RefreshCookieName, out var rawRefresh) &&
                !string.IsNullOrWhiteSpace(rawRefresh))
            {
                var hash = TokenService.HashToken(rawRefresh);
                var token = await db.RefreshTokens.FirstOrDefaultAsync(rt => rt.TokenHash == hash, ct);
                if (token is not null)
                {
                    var now = DateTimeOffset.UtcNow;
                    token.RevokedAt = now;
                    var session = await db.UserSessions.FirstOrDefaultAsync(s => s.Id == token.SessionId, ct);
                    if (session is not null) session.RevokedAt = now;
                    await db.SaveChangesAsync(ct);
                }
            }

            ClearRefreshCookie(httpContext);
            return Results.NoContent();
        });

        group.MapPost("/forgot-password", async (
            ForgotPasswordRequest req,
            AppDbContext db,
            IMessageBus bus,
            IConfiguration config,
            CancellationToken ct) =>
        {
            var normalized = req.Email.Trim().ToUpperInvariant();
            var user = await db.Users.FirstOrDefaultAsync(u => u.NormalizedEmail == normalized, ct);
            if (user is not null)
            {
                var rawToken = TokenService.GenerateOpaqueToken();
                db.VerificationTokens.Add(new VerificationToken
                {
                    UserId = user.Id,
                    Purpose = VerificationPurpose.PasswordReset,
                    TokenHash = TokenService.HashToken(rawToken),
                    ExpiresAt = DateTimeOffset.UtcNow.AddHours(1)
                });
                await db.SaveChangesAsync(ct);

                var frontendUrl = config["FrontendUrl"] ?? "http://localhost:3000";
                var resetLink = $"{frontendUrl}/reset-password?token={Uri.EscapeDataString(rawToken)}";
                await bus.PublishAsync(new SendEmailIntegrationEvent(
                    user.Email,
                    "Reset your VibeKernl password",
                    $"<p><a href=\"{resetLink}\">Reset your password</a></p>",
                    $"Reset your password: {resetLink}"));
            }

            return Results.Accepted();
        });

        group.MapPost("/reset-password", async (
            ResetPasswordRequest req,
            AppDbContext db,
            TokenService tokenService,
            HttpContext httpContext,
            CancellationToken ct) =>
        {
            if (string.IsNullOrWhiteSpace(req.NewPassword) || req.NewPassword.Length < 8)
                return Result.Failure(Error.Validation("auth.weak_password", "Password must be at least 8 characters.")).ToProblemResult(httpContext);

            var hash = TokenService.HashToken(req.Token);
            var tokenRow = await db.VerificationTokens
                .FirstOrDefaultAsync(t => t.TokenHash == hash && t.Purpose == VerificationPurpose.PasswordReset, ct);

            if (tokenRow is null || tokenRow.ConsumedAt is not null || tokenRow.ExpiresAt < DateTimeOffset.UtcNow)
                return Result.Failure(Error.Validation("auth.invalid_or_expired_token", "Reset token is invalid or expired.")).ToProblemResult(httpContext);

            var user = await db.Users.FirstOrDefaultAsync(u => u.Id == tokenRow.UserId, ct);
            if (user is null)
                return Result.Failure(Error.NotFound("auth.user_not_found", "User not found.")).ToProblemResult(httpContext);

            tokenRow.ConsumedAt = DateTimeOffset.UtcNow;
            user.PasswordHash = tokenService.HashPassword(user, req.NewPassword);
            user.UpdatedAt = DateTimeOffset.UtcNow;
            await db.SaveChangesAsync(ct);

            return Results.Ok(new { reset = true });
        });

        group.MapPost("/mfa/setup", async (
            ITenantContext tenantContext,
            AppDbContext db,
            HttpContext httpContext,
            CancellationToken ct) =>
        {
            if (tenantContext.UserId is not { } userId)
                return Results.Unauthorized();

            var user = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == userId, ct);
            if (user is null) return Results.Unauthorized();

            var (secret, uri) = TokenService.GenerateTotpSecret(user.Email);
            var existing = await db.TwoFactorSecrets.FirstOrDefaultAsync(m => m.UserId == userId, ct);
            if (existing is null)
            {
                db.TwoFactorSecrets.Add(new TwoFactorSecret { UserId = userId, EncryptedTotpSecret = secret, IsEnabled = false });
            }
            else
            {
                existing.EncryptedTotpSecret = secret;
                existing.IsEnabled = false;
                existing.UpdatedAt = DateTimeOffset.UtcNow;
            }
            await db.SaveChangesAsync(ct);

            return Results.Ok(new { secret, otpauthUri = uri });
        }).RequireAuthorization();

        group.MapPost("/mfa/enable", async (
            MfaCodeRequest req,
            ITenantContext tenantContext,
            AppDbContext db,
            HttpContext httpContext,
            CancellationToken ct) =>
        {
            if (tenantContext.UserId is not { } userId)
                return Results.Unauthorized();

            var mfa = await db.TwoFactorSecrets.FirstOrDefaultAsync(m => m.UserId == userId, ct);
            if (mfa is null || !TokenService.VerifyTotpCode(mfa.EncryptedTotpSecret, req.Code))
                return Result.Failure(Error.Validation("auth.invalid_mfa_code", "Invalid TOTP code.")).ToProblemResult(httpContext);

            var backupCodes = TokenService.GenerateBackupCodes();
            var hashes = backupCodes.Select(TokenService.HashToken).ToList();

            mfa.IsEnabled = true;
            mfa.EnabledAt = DateTimeOffset.UtcNow;
            mfa.UpdatedAt = DateTimeOffset.UtcNow;
            mfa.BackupCodesHashesJson = JsonSerializer.Serialize(hashes);
            await db.SaveChangesAsync(ct);

            return Results.Ok(new { enabled = true, backupCodes });
        }).RequireAuthorization();

        group.MapPost("/mfa/disable", async (
            MfaDisableRequest req,
            ITenantContext tenantContext,
            AppDbContext db,
            TokenService tokenService,
            HttpContext httpContext,
            CancellationToken ct) =>
        {
            if (tenantContext.UserId is not { } userId)
                return Results.Unauthorized();

            var user = await db.Users.FirstOrDefaultAsync(u => u.Id == userId, ct);
            var mfa = await db.TwoFactorSecrets.FirstOrDefaultAsync(m => m.UserId == userId && m.IsEnabled, ct);
            if (user is null || mfa is null)
                return Result.Failure(Error.Validation("auth.mfa_not_enabled", "MFA is not enabled.")).ToProblemResult(httpContext);

            if (!tokenService.VerifyPassword(user, req.Password) || !TokenService.VerifyTotpCode(mfa.EncryptedTotpSecret, req.Code))
                return Result.Failure(Error.Unauthorized("auth.invalid_credentials", "Invalid password or TOTP code.")).ToProblemResult(httpContext);

            mfa.IsEnabled = false;
            mfa.BackupCodesHashesJson = "[]";
            mfa.UpdatedAt = DateTimeOffset.UtcNow;
            await db.SaveChangesAsync(ct);

            return Results.Ok(new { disabled = true });
        }).RequireAuthorization();
    }

    private static async Task<(string AccessToken, int ExpiresIn)> IssueSessionAndTokensAsync(
        AppDbContext db,
        TokenService tokenService,
        JwtOptions jwtOptions,
        User user,
        HttpContext httpContext,
        CancellationToken ct)
    {
        var ip = httpContext.Connection.RemoteIpAddress?.ToString();
        var ua = httpContext.Request.Headers.UserAgent.ToString();
        var familyId = Guid.CreateVersion7();
        var expiresAt = DateTimeOffset.UtcNow.AddDays(jwtOptions.RefreshTokenDays);

        var session = new UserSession
        {
            UserId = user.Id,
            TokenFamilyId = familyId,
            IpAddress = ip,
            UserAgent = ua,
            ExpiresAt = expiresAt
        };

        var rawRefresh = TokenService.GenerateOpaqueToken(48);
        var refreshToken = new RefreshToken
        {
            SessionId = session.Id,
            UserId = user.Id,
            TokenFamilyId = familyId,
            TokenHash = TokenService.HashToken(rawRefresh),
            ExpiresAt = expiresAt
        };

        db.UserSessions.Add(session);
        db.RefreshTokens.Add(refreshToken);
        db.LoginAttempts.Add(new LoginAttempt { UserId = user.Id, EmailAttempted = user.Email, IpAddress = ip, Succeeded = true });
        await db.SaveChangesAsync(ct);

        SetRefreshCookie(httpContext, rawRefresh, expiresAt);
        var accessToken = tokenService.CreateAccessToken(user);
        return (accessToken, jwtOptions.AccessTokenMinutes * 60);
    }

    private static void SetRefreshCookie(HttpContext context, string token, DateTimeOffset expiresAt)
    {
        context.Response.Cookies.Append(RefreshCookieName, token, new CookieOptions
        {
            HttpOnly = true,
            Secure = context.Request.IsHttps,
            SameSite = SameSiteMode.Lax,
            Path = "/api/v1/auth",
            Expires = expiresAt
        });
    }

    private static void ClearRefreshCookie(HttpContext context)
    {
        context.Response.Cookies.Delete(RefreshCookieName, new CookieOptions
        {
            HttpOnly = true,
            Secure = context.Request.IsHttps,
            SameSite = SameSiteMode.Lax,
            Path = "/api/v1/auth"
        });
    }
}
