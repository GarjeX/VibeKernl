using SaaS.SharedKernel;

namespace SaaS.Api.Modules.Usage.Domain;

public sealed class UsageCounter : IHasTenantId
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public Guid TenantId { get; set; }
    public string MetricKey { get; set; } = string.Empty; // users, sub_scopes, storage_bytes, api_requests, background_jobs
    public DateTimeOffset PeriodStart { get; set; }
    public DateTimeOffset PeriodEnd { get; set; }
    public long CurrentValue { get; set; }
    public long? LimitValue { get; set; } // null = unlimited
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
}

public sealed class UsageRecord : IHasTenantId
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public Guid TenantId { get; set; }
    public string MetricKey { get; set; } = string.Empty;
    public long Delta { get; set; }
    public string? ResourceId { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}
