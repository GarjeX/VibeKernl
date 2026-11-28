using SaaS.SharedKernel;

namespace SaaS.Api.Modules.Billing.Domain;

public enum BillingProviderType
{
    Stripe = 0,
    Razorpay = 1
}

public enum SubscriptionStatus
{
    Trialing = 0,
    Active = 1,
    PastDue = 2,
    Cancelled = 3,
    Incomplete = 4
}

public enum PaymentEventStatus
{
    Processed = 0,
    IgnoredStale = 1,
    Failed = 2
}

public sealed class Plan
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public string Code { get; set; } = string.Empty; // free, basic, professional, enterprise
    public string Name { get; set; } = string.Empty;
    public long MonthlyPriceCents { get; set; }
    public long AnnualPriceCents { get; set; }
    public int TrialDays { get; set; }
    public string EntitlementsJson { get; set; } = "{}";
    public string QuotaLimitsJson { get; set; } = "{}";
    public bool IsActive { get; set; } = true;
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}

public sealed class Subscription : IHasTenantId
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public Guid TenantId { get; set; }
    public Guid PlanId { get; set; }
    public BillingProviderType Provider { get; set; } = BillingProviderType.Stripe;
    public string? ProviderCustomerId { get; set; }
    public string? ProviderSubscriptionId { get; set; }
    public SubscriptionStatus Status { get; set; } = SubscriptionStatus.Active;
    public string BillingCycle { get; set; } = "monthly"; // monthly | annual
    public DateTimeOffset CurrentPeriodStart { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset CurrentPeriodEnd { get; set; } = DateTimeOffset.UtcNow.AddMonths(1);
    public DateTimeOffset? TrialEndsAt { get; set; }
    public bool CancelAtPeriodEnd { get; set; }
    public long SubscriptionVersion { get; set; } = 1;
    public DateTimeOffset LastProviderEventAt { get; set; } = DateTimeOffset.MinValue;
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
}

public sealed class Invoice : IHasTenantId
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public Guid TenantId { get; set; }
    public Guid SubscriptionId { get; set; }
    public string InvoiceNumber { get; set; } = string.Empty;
    public BillingProviderType Provider { get; set; }
    public string? ProviderInvoiceId { get; set; }
    public long AmountCents { get; set; }
    public string Currency { get; set; } = "USD";
    public string Status { get; set; } = "Paid"; // Draft | Open | Paid | Void
    public string? HostedInvoiceUrl { get; set; }
    public DateTimeOffset IssuedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? PaidAt { get; set; }
}

public sealed class PaymentEvent
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public Guid? TenantId { get; set; }
    public BillingProviderType Provider { get; set; }
    public string ProviderEventId { get; set; } = string.Empty;
    public string EventType { get; set; } = string.Empty;
    public DateTimeOffset ProviderEventCreatedAt { get; set; }
    public string PayloadJson { get; set; } = "{}";
    public PaymentEventStatus Status { get; set; } = PaymentEventStatus.Processed;
    public string? ErrorMessage { get; set; }
    public DateTimeOffset ReceivedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? ProcessedAt { get; set; }
}
