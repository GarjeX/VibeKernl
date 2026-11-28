namespace SaaS.Api.Modules.Auth.Contracts;

public interface IAuthPasswordService
{
    Task<bool> VerifyPasswordAsync(Guid userId, string password, CancellationToken ct = default);
    Task<bool> ChangePasswordAsync(Guid userId, string newPassword, CancellationToken ct = default);
}
