using SaaS.SharedKernel;

namespace SaaS.Api.Modules.AuditLogs.Domain;

public sealed class AuditLog : IHasTenantId, IHasOptionalScopeId
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public Guid TenantId { get; set; }
    public Guid? ActorUserId { get; set; }
    public Guid? ScopeId { get; set; }
    public string Action { get; set; } = string.Empty;
    public string ResourceType { get; set; } = string.Empty;
    public string? ResourceId { get; set; }
    public string? IpAddress { get; set; }
    public string? UserAgent { get; set; }
    public string MetadataJson { get; set; } = "{}";
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}
