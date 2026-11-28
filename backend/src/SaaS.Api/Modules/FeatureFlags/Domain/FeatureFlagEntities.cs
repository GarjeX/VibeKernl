using SaaS.SharedKernel;

namespace SaaS.Api.Modules.FeatureFlags.Domain;

public sealed class FeatureFlag
{
    public string Key { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }
    public bool GlobalDefaultEnabled { get; set; }
    public int RolloutPercentage { get; set; } // 0-100
    public string? TargetPlanCodesJson { get; set; } // e.g. ["professional","enterprise"]
    public string Environment { get; set; } = "Development";
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
}

public sealed class FeatureFlagRule : IHasTenantId
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public Guid TenantId { get; set; }
    public string FlagKey { get; set; } = string.Empty;
    public bool IsEnabled { get; set; }
    public string? Reason { get; set; }
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
}

public sealed class FeatureFlagHistory
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public string FlagKey { get; set; } = string.Empty;
    public Guid? TenantId { get; set; }
    public Guid? ActorUserId { get; set; }
    public bool NewValue { get; set; }
    public string? Reason { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}
