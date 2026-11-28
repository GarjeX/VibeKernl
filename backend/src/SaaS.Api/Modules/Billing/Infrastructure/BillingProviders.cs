using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using SaaS.Api.Modules.Billing.Contracts;
using SaaS.Api.Modules.Billing.Domain;

namespace SaaS.Api.Modules.Billing.Infrastructure;

public sealed class BillingProviderOptions
{
    public string StripeWebhookSecret { get; set; } = "whsec_dev_stripe_secret";
    public string RazorpayWebhookSecret { get; set; } = "whsec_dev_razorpay_secret";
}

public sealed class StripeBillingProvider(BillingProviderOptions options) : IBillingProvider
{
    public BillingProviderType ProviderType => BillingProviderType.Stripe;

    public bool VerifyWebhookSignature(string rawBody, string? signatureHeader)
    {
        if (string.IsNullOrWhiteSpace(signatureHeader)) return false;

        // Format: t=1700000000,v1=<hex>
        string? timestamp = null;
        string? v1 = null;
        foreach (var part in signatureHeader.Split(',', StringSplitOptions.RemoveEmptyEntries))
        {
            var kv = part.Split('=', 2);
            if (kv.Length != 2) continue;
            if (kv[0].Trim() == "t") timestamp = kv[1].Trim();
            if (kv[0].Trim() == "v1") v1 = kv[1].Trim();
        }
        if (timestamp is null || v1 is null) return false;

        var signedPayload = $"{timestamp}.{rawBody}";
        var expected = ComputeHmacHex(options.StripeWebhookSecret, signedPayload);
        return CryptographicOperations.FixedTimeEquals(
            Encoding.UTF8.GetBytes(expected),
            Encoding.UTF8.GetBytes(v1.ToLowerInvariant()));
    }

    public ParsedWebhookEvent ParseWebhookEvent(string rawBody)
    {
        using var doc = JsonDocument.Parse(rawBody);
        var root = doc.RootElement;

        var eventId = root.GetProperty("id").GetString()!;
        var eventType = root.GetProperty("type").GetString()!;
        var createdUnix = root.GetProperty("created").GetInt64();
        var createdAt = DateTimeOffset.FromUnixTimeSeconds(createdUnix);

        var dataObj = root.GetProperty("data").GetProperty("object");
        Guid? tenantId = dataObj.TryGetProperty("tenant_id", out var tidProp) && Guid.TryParse(tidProp.GetString(), out var tid) ? tid : null;
        var subId = dataObj.TryGetProperty("subscription_id", out var subProp) ? subProp.GetString() : null;
        var planCode = dataObj.TryGetProperty("plan_code", out var planProp) ? planProp.GetString() : null;
        SubscriptionStatus? status = dataObj.TryGetProperty("status", out var stProp) && Enum.TryParse<SubscriptionStatus>(stProp.GetString(), true, out var st) ? st : null;
        long? version = dataObj.TryGetProperty("subscription_version", out var verProp) && verProp.TryGetInt64(out var v) ? v : null;
        long? amountCents = dataObj.TryGetProperty("amount_cents", out var amtProp) && amtProp.TryGetInt64(out var a) ? a : null;
        var currency = dataObj.TryGetProperty("currency", out var curProp) ? curProp.GetString() : "USD";
        var invId = dataObj.TryGetProperty("invoice_id", out var invProp) ? invProp.GetString() : null;

        return new ParsedWebhookEvent(eventId, eventType, createdAt, tenantId, subId, planCode, status, version, amountCents, currency, invId);
    }

    public Task<CheckoutSessionResult> CreateCheckoutSessionAsync(Guid tenantId, string planCode, string billingCycle, string returnUrl, CancellationToken ct = default)
    {
        var sessionId = $"cs_stripe_{Guid.CreateVersion7():N}";
        return Task.FromResult(new CheckoutSessionResult(sessionId, $"{returnUrl}?session_id={sessionId}&provider=stripe", BillingProviderType.Stripe));
    }

    public Task<string> CreatePortalSessionUrlAsync(Guid tenantId, string returnUrl, CancellationToken ct = default) =>
        Task.FromResult($"{returnUrl}?portal=stripe");

    public Task<ProviderSubscriptionSnapshot> FetchSubscriptionAsync(string providerSubscriptionId, CancellationToken ct = default) =>
        Task.FromResult(new ProviderSubscriptionSnapshot(
            providerSubscriptionId,
            SubscriptionStatus.Active,
            "professional",
            DateTimeOffset.UtcNow,
            DateTimeOffset.UtcNow.AddMonths(1)));

    public static string ComputeHmacHex(string secret, string payload)
    {
        using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(secret));
        return Convert.ToHexStringLower(hmac.ComputeHash(Encoding.UTF8.GetBytes(payload)));
    }
}

public sealed class RazorpayBillingProvider(BillingProviderOptions options) : IBillingProvider
{
    public BillingProviderType ProviderType => BillingProviderType.Razorpay;

    public bool VerifyWebhookSignature(string rawBody, string? signatureHeader)
    {
        if (string.IsNullOrWhiteSpace(signatureHeader)) return false;
        var expected = StripeBillingProvider.ComputeHmacHex(options.RazorpayWebhookSecret, rawBody);
        return CryptographicOperations.FixedTimeEquals(
            Encoding.UTF8.GetBytes(expected),
            Encoding.UTF8.GetBytes(signatureHeader.Trim().ToLowerInvariant()));
    }

    public ParsedWebhookEvent ParseWebhookEvent(string rawBody)
    {
        using var doc = JsonDocument.Parse(rawBody);
        var root = doc.RootElement;

        var eventId = root.GetProperty("id").GetString()!;
        var eventType = root.GetProperty("event").GetString()!;
        var createdUnix = root.GetProperty("created_at").GetInt64();
        var createdAt = DateTimeOffset.FromUnixTimeSeconds(createdUnix);

        var payload = root.GetProperty("payload");
        Guid? tenantId = payload.TryGetProperty("tenant_id", out var tidProp) && Guid.TryParse(tidProp.GetString(), out var tid) ? tid : null;
        var subId = payload.TryGetProperty("subscription_id", out var subProp) ? subProp.GetString() : null;
        var planCode = payload.TryGetProperty("plan_code", out var planProp) ? planProp.GetString() : null;
        SubscriptionStatus? status = payload.TryGetProperty("status", out var stProp) && Enum.TryParse<SubscriptionStatus>(stProp.GetString(), true, out var st) ? st : null;
        long? version = payload.TryGetProperty("subscription_version", out var verProp) && verProp.TryGetInt64(out var v) ? v : null;
        long? amountCents = payload.TryGetProperty("amount_cents", out var amtProp) && amtProp.TryGetInt64(out var a) ? a : null;
        var currency = payload.TryGetProperty("currency", out var curProp) ? curProp.GetString() : "INR";
        var invId = payload.TryGetProperty("invoice_id", out var invProp) ? invProp.GetString() : null;

        return new ParsedWebhookEvent(eventId, eventType, createdAt, tenantId, subId, planCode, status, version, amountCents, currency, invId);
    }

    public Task<CheckoutSessionResult> CreateCheckoutSessionAsync(Guid tenantId, string planCode, string billingCycle, string returnUrl, CancellationToken ct = default)
    {
        var sessionId = $"sub_rzp_{Guid.CreateVersion7():N}";
        return Task.FromResult(new CheckoutSessionResult(sessionId, $"{returnUrl}?session_id={sessionId}&provider=razorpay", BillingProviderType.Razorpay));
    }

    public Task<string> CreatePortalSessionUrlAsync(Guid tenantId, string returnUrl, CancellationToken ct = default) =>
        Task.FromResult($"{returnUrl}?portal=razorpay");

    public Task<ProviderSubscriptionSnapshot> FetchSubscriptionAsync(string providerSubscriptionId, CancellationToken ct = default) =>
        Task.FromResult(new ProviderSubscriptionSnapshot(
            providerSubscriptionId,
            SubscriptionStatus.Active,
            "professional",
            DateTimeOffset.UtcNow,
            DateTimeOffset.UtcNow.AddMonths(1)));
}
