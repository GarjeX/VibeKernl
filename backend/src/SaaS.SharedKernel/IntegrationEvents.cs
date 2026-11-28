namespace SaaS.SharedKernel;

/// <summary>
/// Cross-module integration event persisted in Wolverine's PostgreSQL outbox to record immutable audit entries.
/// </summary>
public sealed record AuditLogIntegrationEvent(
    Guid TenantId,
    Guid? ActorUserId,
    Guid? ScopeId,
    string Action,
    string ResourceType,
    string? ResourceId,
    string? IpAddress,
    string? UserAgent,
    string MetadataJson,
    DateTimeOffset OccurredAtUtc);

/// <summary>
/// Cross-module integration event persisted in Wolverine's PostgreSQL outbox to send transactional emails.
/// </summary>
public sealed record SendEmailIntegrationEvent(
    string ToEmail,
    string Subject,
    string HtmlBody,
    string TextBody);

/// <summary>
/// Emitted when a tenant quota crosses 80%, 95%, or 100% threshold.
/// </summary>
public sealed record QuotaThresholdIntegrationEvent(
    Guid TenantId,
    string MetricKey,
    long CurrentValue,
    long LimitValue,
    int ThresholdPercent,
    DateTimeOffset OccurredAtUtc);

/// <summary>
/// Emitted when a feature flag or tenant rule changes so HybridCache can invalidate immediately.
/// </summary>
public sealed record FeatureFlagUpdatedIntegrationEvent(
    string FlagKey,
    Guid? TenantId);
