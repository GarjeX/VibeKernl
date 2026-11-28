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
