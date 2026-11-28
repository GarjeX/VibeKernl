using System.Text;
using Microsoft.EntityFrameworkCore;
using SaaS.Api.Infrastructure.Persistence;
using SaaS.Api.Infrastructure.Security;
using SaaS.Api.Infrastructure.Web;
using SaaS.Api.Modules.Billing.Application;
using SaaS.Api.Modules.Billing.Contracts;
using SaaS.Api.Modules.Billing.Domain;
using SaaS.SharedKernel;
using Wolverine;

namespace SaaS.Api.Modules.Billing.Endpoints;

public sealed record CreateCheckoutRequest(string PlanCode, string BillingCycle, string Provider, string ReturnUrl);
public sealed record CreatePortalRequest(string ReturnUrl);

public static class BillingEndpoints
{
    public static void MapBillingEndpoints(this IEndpointRouteBuilder app)
    {
        // Public plans catalog
        app.MapGet("/api/v1/plans", async (AppDbContext db, CancellationToken ct) =>
        {
            var plans = await db.Plans.AsNoTracking()
                .Where(p => p.IsActive)
                .OrderBy(p => p.MonthlyPriceCents)
                .ToListAsync(ct);
            return Results.Ok(plans);
        }).WithTags("Billing");

        // Tenant Billing Endpoints
        var group = app.MapGroup("/api/v1/organizations/{organizationId:guid}/billing")
            .WithTags("Billing")
            .RequireAuthorization();

        group.MapGet("/subscription", async (Guid organizationId, AppDbContext db, CancellationToken ct) =>
        {
            await using var tx = await db.Database.BeginTransactionAsync(ct);
            var sub = await db.Subscriptions.AsNoTracking()
                .FirstOrDefaultAsync(s => s.TenantId == organizationId, ct);

            Plan? plan = sub is not null
                ? await db.Plans.AsNoTracking().FirstOrDefaultAsync(p => p.Id == sub.PlanId, ct)
                : await db.Plans.AsNoTracking().FirstOrDefaultAsync(p => p.Code == "free", ct);
            await tx.CommitAsync(ct);

            return Results.Ok(new
            {
                subscription = sub,
                plan
            });
        }).RequirePermission(PermissionCatalog.BillingRead);

        group.MapGet("/invoices", async (Guid organizationId, AppDbContext db, CancellationToken ct) =>
        {
            await using var tx = await db.Database.BeginTransactionAsync(ct);
            var invoices = await db.Invoices.AsNoTracking()
                .Where(i => i.TenantId == organizationId)
                .OrderByDescending(i => i.IssuedAt)
                .ToListAsync(ct);
            await tx.CommitAsync(ct);
            return Results.Ok(invoices);
        }).RequirePermission(PermissionCatalog.BillingRead);

        group.MapPost("/checkout", async (
            Guid organizationId,
            CreateCheckoutRequest req,
            IEnumerable<IBillingProvider> providers,
            AppDbContext db,
            ITenantContext tenantContext,
            IMessageBus bus,
            HttpContext httpContext,
            CancellationToken ct) =>
        {
            var providerType = Enum.TryParse<BillingProviderType>(req.Provider, true, out var pt) ? pt : BillingProviderType.Stripe;
            var provider = providers.First(p => p.ProviderType == providerType);

            var plan = await db.Plans.AsNoTracking().FirstOrDefaultAsync(p => p.Code == req.PlanCode.ToLowerInvariant(), ct);
            if (plan is null)
                return Result.Failure(Error.NotFound("billing.plan_not_found", "Plan not found.")).ToProblemResult(httpContext);

            var session = await provider.CreateCheckoutSessionAsync(organizationId, plan.Code, req.BillingCycle, req.ReturnUrl, ct);

            await using var tx = await db.Database.BeginTransactionAsync(ct);
            var sub = await db.Subscriptions.FirstOrDefaultAsync(s => s.TenantId == organizationId, ct);
            if (sub is null)
            {
                sub = new Subscription
                {
                    TenantId = organizationId,
                    PlanId = plan.Id,
                    Provider = providerType,
                    ProviderSubscriptionId = session.SessionId,
                    BillingCycle = req.BillingCycle,
                    Status = SubscriptionStatus.Active
                };
                db.Subscriptions.Add(sub);
            }
            else
            {
                sub.PlanId = plan.Id;
                sub.Provider = providerType;
                sub.BillingCycle = req.BillingCycle;
                sub.Status = SubscriptionStatus.Active;
                sub.CancelAtPeriodEnd = false;
                sub.UpdatedAt = DateTimeOffset.UtcNow;
            }
            await db.SaveChangesAsync(ct);
            await bus.PublishAsync(new AuditLogIntegrationEvent(
                organizationId, tenantContext.UserId, tenantContext.ScopeId,
                "billing.checkout_initiated", "Subscription", sub.Id.ToString(),
                httpContext.Connection.RemoteIpAddress?.ToString(),
                httpContext.Request.Headers.UserAgent.ToString(),
                $"{{\"plan\":\"{plan.Code}\"}}",
                DateTimeOffset.UtcNow));
            await tx.CommitAsync(ct);

            return Results.Ok(session);
        }).RequirePermission(PermissionCatalog.BillingManage);

        group.MapPost("/portal", async (
            Guid organizationId,
            CreatePortalRequest req,
            IEnumerable<IBillingProvider> providers,
            AppDbContext db,
            CancellationToken ct) =>
        {
            await using var tx = await db.Database.BeginTransactionAsync(ct);
            var sub = await db.Subscriptions.AsNoTracking().FirstOrDefaultAsync(s => s.TenantId == organizationId, ct);
            await tx.CommitAsync(ct);

            var providerType = sub?.Provider ?? BillingProviderType.Stripe;
            var provider = providers.First(p => p.ProviderType == providerType);
            var url = await provider.CreatePortalSessionUrlAsync(organizationId, req.ReturnUrl, ct);
            return Results.Ok(new { url });
        }).RequirePermission(PermissionCatalog.BillingManage);

        group.MapPost("/cancel", async (
            Guid organizationId,
            AppDbContext db,
            ITenantContext tenantContext,
            IMessageBus bus,
            HttpContext httpContext,
            CancellationToken ct) =>
        {
            await using var tx = await db.Database.BeginTransactionAsync(ct);
            var sub = await db.Subscriptions.FirstOrDefaultAsync(s => s.TenantId == organizationId, ct);
            if (sub is null) return Results.NotFound();

            sub.CancelAtPeriodEnd = true;
            sub.UpdatedAt = DateTimeOffset.UtcNow;
            await db.SaveChangesAsync(ct);

            await bus.PublishAsync(new AuditLogIntegrationEvent(
                organizationId, tenantContext.UserId, tenantContext.ScopeId,
                "billing.subscription_cancelled", "Subscription", sub.Id.ToString(),
                httpContext.Connection.RemoteIpAddress?.ToString(),
                httpContext.Request.Headers.UserAgent.ToString(),
                "{}",
                DateTimeOffset.UtcNow));
            await tx.CommitAsync(ct);
            return Results.Ok(sub);
        }).RequirePermission(PermissionCatalog.BillingManage);

        // Reconciliation endpoint: fetches authoritative state from provider API
        group.MapPost("/reconcile", async (
            Guid organizationId,
            IEnumerable<IBillingProvider> providers,
            AppDbContext db,
            CancellationToken ct) =>
        {
            await using var tx = await db.Database.BeginTransactionAsync(ct);
            var sub = await db.Subscriptions.FirstOrDefaultAsync(s => s.TenantId == organizationId, ct);
            if (sub is null || string.IsNullOrWhiteSpace(sub.ProviderSubscriptionId))
            {
                await tx.CommitAsync(ct);
                return Results.Ok(new { reconciled = false, reason = "No active provider subscription" });
            }

            var provider = providers.First(p => p.ProviderType == sub.Provider);
            var snapshot = await provider.FetchSubscriptionAsync(sub.ProviderSubscriptionId, ct);
            sub.Status = snapshot.Status;
            sub.CurrentPeriodStart = snapshot.CurrentPeriodStart;
            sub.CurrentPeriodEnd = snapshot.CurrentPeriodEnd;
            sub.UpdatedAt = DateTimeOffset.UtcNow;
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);

            return Results.Ok(new { reconciled = true, status = sub.Status.ToString() });
        }).RequirePermission(PermissionCatalog.BillingManage);

        // Webhooks (Stripe & Razorpay) — signature-verified, idempotent, order-safe
        app.MapPost("/api/v1/webhooks/billing/{providerName}", async (
            string providerName,
            IEnumerable<IBillingProvider> providers,
            BillingWebhookProcessor processor,
            HttpRequest request,
            CancellationToken ct) =>
        {
            if (!Enum.TryParse<BillingProviderType>(providerName, true, out var providerType))
                return Results.BadRequest(new { error = "Unknown billing provider." });

            var provider = providers.First(p => p.ProviderType == providerType);
            using var reader = new StreamReader(request.Body, Encoding.UTF8);
            var rawBody = await reader.ReadToEndAsync(ct);

            var sigHeader = providerType == BillingProviderType.Stripe
                ? request.Headers["Stripe-Signature"].FirstOrDefault()
                : request.Headers["X-Razorpay-Signature"].FirstOrDefault();

            if (!provider.VerifyWebhookSignature(rawBody, sigHeader))
                return Results.Unauthorized();

            var result = await processor.ProcessAsync(provider, rawBody, ct);
            return Results.Ok(result);
        }).WithTags("BillingWebhooks").AllowAnonymous();
    }
}
