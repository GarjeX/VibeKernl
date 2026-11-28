namespace SaaS.SharedKernel;

/// <summary>
/// Marks an entity as strictly scoped to a single tenant (enforced via PostgreSQL FORCE ROW LEVEL SECURITY).
/// </summary>
public interface IHasTenantId
{
    Guid TenantId { get; }
}

/// <summary>
/// Marks an entity as optionally bound to a hierarchical sub-scope within a tenant.
/// </summary>
public interface IHasOptionalScopeId
{
    Guid? ScopeId { get; }
}
