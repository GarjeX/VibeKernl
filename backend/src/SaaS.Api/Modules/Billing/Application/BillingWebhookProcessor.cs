using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using SaaS.Api.Infrastructure.Persistence;
using SaaS.Api.Modules.Billing.Contracts;
using SaaS.Api.Modules.Billing.Domain;
using SaaS.Api.Modules.Organizations.Application;
using SaaS.SharedKernel;
using Wolverine;

namespace SaaS.Api.Modules.Billing.Application;

public sealed record WebhookProcessResult(bool Accepted, string Status, bool Duplicate);

public sealed class BillingWebhookProcessor(
    AppDbContext db,
    TenantContext tenantContext,
    TenantSequenceService sequenceService,
    IMessageBus bus)
{
    public async Task<WebhookProcessResult> ProcessAsync(
        IBillingProvider provider,
        string rawBody,
        CancellationToken ct = default)
    {
        var parsed = provider.ParseWebhookEvent(rawBody);

        tenantContext.EnableBypassRls();
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        try
        {
            // 1. Idempotent deduplication via unique (provider, provider_event_id)
            var existingEvent = await db.PaymentEvents.AsNoTracking()
                .AnyAsync(e => e.Provider == provider.ProviderType && e.ProviderEventId == parsed.ProviderEventId, ct);
            if (existingEvent)
            {
                await tx.RollbackAsync(ct);
                return new WebhookProcessResult(true, "DuplicateIgnored", true);
            }

            var paymentEvent = new PaymentEvent
            {
                TenantId = parsed.TenantId,
                Provider = provider.ProviderType,
                ProviderEventId = parsed.ProviderEventId,
                EventType = parsed.EventType,
                ProviderEventCreatedAt = parsed.EventCreatedAt,
                PayloadJson = rawBody,
                Status = PaymentEventStatus.Processed,
                ProcessedAt = DateTimeOffset.UtcNow
            };

            db.PaymentEvents.Add(paymentEvent);
            try
            {
                await db.SaveChangesAsync(ct);
            }
            catch (Exception ex)
            {
                var isUnique = (ex is DbUpdateException && (
                    ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation } ||
                    ex.GetBaseException() is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation } ||
                    ex.ToString().Contains("ux_payment_events_provider_event_id") ||
                    ex.ToString().Contains("23505")))
                    || (ex.GetBaseException() is PostgresException pe && pe.SqlState == "23505");

                if (isUnique)
                {
                    await tx.RollbackAsync(ct);
                    return new WebhookProcessResult(true, "DuplicateIgnored", true);
                }

                throw;
            }

            if (parsed.TenantId is not { } tenantId)
            {
                await tx.CommitAsync(ct);
                return new WebhookProcessResult(true, "ProcessedNoTenant", false);
            }

            // 2. Lock tenant subscription row with FOR UPDATE
            var lockedSub = await db.Subscriptions
                .FromSqlRaw(
                    """
                    SELECT * FROM subscriptions
                    WHERE tenant_id = {0}
                    FOR UPDATE
                    """,
                    tenantId)
                .FirstOrDefaultAsync(ct);

            if (lockedSub is null)
            {
                var defaultPlan = await db.Plans.FirstAsync(p => p.Code == (parsed.PlanCode ?? "free"), ct);
                lockedSub = new Subscription
                {
                    TenantId = tenantId,
                    PlanId = defaultPlan.Id,
                    Provider = provider.ProviderType,
                    ProviderSubscriptionId = parsed.ProviderSubscriptionId,
                    Status = parsed.NewStatus ?? SubscriptionStatus.Active,
                    LastProviderEventAt = parsed.EventCreatedAt,
                    SubscriptionVersion = parsed.SubscriptionVersion ?? 1
                };
                db.Subscriptions.Add(lockedSub);
            }
            else
            {
                // 3. Out-of-order guard: compare provider_event_created_at and subscription_version
                var isOlderByTime = parsed.EventCreatedAt < lockedSub.LastProviderEventAt;
                var isOlderByVersion = parsed.SubscriptionVersion is { } incomingVer && incomingVer < lockedSub.SubscriptionVersion;

                if (isOlderByTime || isOlderByVersion)
                {
                    paymentEvent.Status = PaymentEventStatus.IgnoredStale;
                    await db.SaveChangesAsync(ct);
                    await tx.CommitAsync(ct);
                    return new WebhookProcessResult(true, "IgnoredStale", false);
                }

                if (parsed.NewStatus is { } newStatus)
                    lockedSub.Status = newStatus;

                if (!string.IsNullOrWhiteSpace(parsed.ProviderSubscriptionId))
                    lockedSub.ProviderSubscriptionId = parsed.ProviderSubscriptionId;

                if (!string.IsNullOrWhiteSpace(parsed.PlanCode))
                {
                    var newPlan = await db.Plans.AsNoTracking().FirstOrDefaultAsync(p => p.Code == parsed.PlanCode, ct);
                    if (newPlan is not null)
                        lockedSub.PlanId = newPlan.Id;
                }

                lockedSub.LastProviderEventAt = parsed.EventCreatedAt;
                lockedSub.SubscriptionVersion = parsed.SubscriptionVersion ?? (lockedSub.SubscriptionVersion + 1);
                lockedSub.UpdatedAt = DateTimeOffset.UtcNow;
            }

            // 4. Create invoice if invoice payload is present
            if (parsed.InvoiceAmountCents is { } amountCents)
            {
                var seq = await sequenceService.NextAsync(tenantId, "invoice", ct);
                db.Invoices.Add(new Invoice
                {
                    TenantId = tenantId,
                    SubscriptionId = lockedSub.Id,
                    InvoiceNumber = $"INV-{seq:D6}",
                    Provider = provider.ProviderType,
                    ProviderInvoiceId = parsed.ProviderInvoiceId,
                    AmountCents = amountCents,
                    Currency = parsed.InvoiceCurrency ?? "USD",
                    Status = "Paid",
                    PaidAt = parsed.EventCreatedAt
                });
            }

            await db.SaveChangesAsync(ct);

            await bus.PublishAsync(new AuditLogIntegrationEvent(
                tenantId, null, null,
                $"billing.{parsed.EventType}", "Subscription", lockedSub.Id.ToString(),
                null, "billing-webhook",
                JsonSerializer.Serialize(new { provider = provider.ProviderType.ToString(), eventId = parsed.ProviderEventId, status = lockedSub.Status.ToString() }),
                DateTimeOffset.UtcNow));

            await tx.CommitAsync(ct);
            return new WebhookProcessResult(true, "Processed", false);
        }
        finally
        {
            tenantContext.ClearBypassRls();
        }
    }
}
