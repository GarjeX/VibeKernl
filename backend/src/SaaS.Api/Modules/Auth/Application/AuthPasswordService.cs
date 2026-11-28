using Microsoft.EntityFrameworkCore;
using SaaS.Api.Infrastructure.Persistence;
using SaaS.Api.Modules.Auth.Contracts;
using SaaS.Api.Modules.Auth.Infrastructure;

namespace SaaS.Api.Modules.Auth.Application;

public sealed class AuthPasswordService(AppDbContext db, TokenService tokenService) : IAuthPasswordService
{
    public async Task<bool> VerifyPasswordAsync(Guid userId, string password, CancellationToken ct = default)
    {
        var user = await db.Users.FirstOrDefaultAsync(u => u.Id == userId, ct);
        return user is not null && tokenService.VerifyPassword(user, password);
    }

    public async Task<bool> ChangePasswordAsync(Guid userId, string newPassword, CancellationToken ct = default)
    {
        var user = await db.Users.FirstOrDefaultAsync(u => u.Id == userId, ct);
        if (user is null) return false;
        user.PasswordHash = tokenService.HashPassword(user, newPassword);
        user.UpdatedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(ct);
        return true;
    }
}
