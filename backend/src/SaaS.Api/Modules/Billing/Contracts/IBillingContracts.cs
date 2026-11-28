using SaaS.Api.Modules.Billing.Domain;

namespace SaaS.Api.Modules.Billing.Contracts;

public sealed record CheckoutSessionResult(string SessionId, string CheckoutUrl, BillingProviderType Provider);

public sealed record ParsedWebhookEvent(
    string ProviderEventId,
    string EventType,
    DateTimeOffset EventCreatedAt,
    Guid? TenantId,
    string? ProviderSubscriptionId,
    string? PlanCode,
    SubscriptionStatus? NewStatus,
    long? SubscriptionVersion,
    long? InvoiceAmountCents,
    string? InvoiceCurrency,
    string? ProviderInvoiceId);

public sealed record ProviderSubscriptionSnapshot(
    string ProviderSubscriptionId,
    SubscriptionStatus Status,
    string PlanCode,
    DateTimeOffset CurrentPeriodStart,
    DateTimeOffset CurrentPeriodEnd);

public interface IBillingProvider
{
    BillingProviderType ProviderType { get; }
    bool VerifyWebhookSignature(string rawBody, string? signatureHeader);
    ParsedWebhookEvent ParseWebhookEvent(string rawBody);
    Task<CheckoutSessionResult> CreateCheckoutSessionAsync(Guid tenantId, string planCode, string billingCycle, string returnUrl, CancellationToken ct = default);
    Task<string> CreatePortalSessionUrlAsync(Guid tenantId, string returnUrl, CancellationToken ct = default);
    Task<ProviderSubscriptionSnapshot> FetchSubscriptionAsync(string providerSubscriptionId, CancellationToken ct = default);
}
