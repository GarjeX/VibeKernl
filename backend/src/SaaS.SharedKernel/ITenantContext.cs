namespace SaaS.SharedKernel;

/// <summary>
/// Provides the resolved tenant, optional sub-scope, and actor identity for the current request.
/// </summary>
public interface ITenantContext
{
    Guid? TenantId { get; }
    Guid? ScopeId { get; }
    Guid? UserId { get; }
    Guid? MembershipId { get; }
    bool BypassRls { get; }
    bool IsOrganizationSuspended { get; }
    IReadOnlySet<string> EffectivePermissions { get; }

    bool HasPermission(string permission) => EffectivePermissions.Contains(permission);
}

public sealed class TenantContext : ITenantContext
{
    public Guid? TenantId { get; private set; }
    public Guid? ScopeId { get; private set; }
    public Guid? UserId { get; private set; }
    public Guid? MembershipId { get; private set; }
    public bool BypassRls { get; private set; }
    public bool IsOrganizationSuspended { get; private set; }
    public IReadOnlySet<string> EffectivePermissions { get; private set; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

    public void SetUser(Guid userId)
    {
        UserId = userId;
    }

    public void SetTenant(
        Guid tenantId,
        Guid membershipId,
        Guid? scopeId,
        bool isSuspended,
        IReadOnlySet<string> permissions)
    {
        TenantId = tenantId;
        MembershipId = membershipId;
        ScopeId = scopeId;
        IsOrganizationSuspended = isSuspended;
        EffectivePermissions = permissions;
    }

    public void EnableBypassRls()
    {
        BypassRls = true;
    }

    public void ClearBypassRls()
    {
        BypassRls = false;
    }
}
