using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using SaaS.Api.Infrastructure.Persistence;
using SaaS.Api.Modules.Auth.Domain;
using SaaS.Api.Modules.Auth.Infrastructure;
using SaaS.Api.Modules.Billing.Domain;
using SaaS.Api.Modules.Billing.Infrastructure;
using SaaS.Api.Modules.FeatureFlags.Domain;
using SaaS.Api.Modules.Notifications.Domain;
using SaaS.Api.Modules.Usage.Domain;
using Shouldly;

namespace SaaS.IntegrationTests;

public sealed class Release2Tests : IClassFixture<PostgresFixture>
{
    private readonly PostgresFixture _postgres;

    public Release2Tests(PostgresFixture postgres)
    {
        _postgres = postgres;
    }

    private static string SignStripe(string body, string secret = "whsec_dev_stripe_secret")
    {
        var ts = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        var sig = StripeBillingProvider.ComputeHmacHex(secret, $"{ts}.{body}");
        return $"t={ts},v1={sig}";
    }

    private static string SignRazorpay(string body, string secret = "whsec_dev_razorpay_secret") =>
        StripeBillingProvider.ComputeHmacHex(secret, body);

    [Fact]
    public async Task R2_01_02_03_Billing_Webhooks_Idempotency_OutOfOrder_And_Retry()
    {
        await using var factory = new Release1ApiFactory(_postgres);
        var client = factory.CreateClient();

        var tenantId = Guid.CreateVersion7();
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var tc = scope.ServiceProvider.GetRequiredService<SaaS.SharedKernel.TenantContext>();
            tc.EnableBypassRls();
            await using var tx = await db.Database.BeginTransactionAsync();
            var ownerId = Guid.CreateVersion7();
            db.Users.Add(new User
            {
                Id = ownerId,
                Email = $"b-{tenantId:N}@test.local",
                NormalizedEmail = $"B-{tenantId:N}@TEST.LOCAL",
                PasswordHash = "hash",
                EmailVerified = true,
                Status = UserStatus.Active
            });
            db.Organizations.Add(new SaaS.Api.Modules.Organizations.Domain.Organization
            {
                Id = tenantId,
                Name = "Billing Corp",
                Slug = $"billing-{tenantId:N}"[..20],
                CreatedByUserId = ownerId
            });
            await db.SaveChangesAsync();
            await tx.CommitAsync();
            tc.ClearBypassRls();
        }

        // 1. Idempotency: Replay identical Stripe webhook 3x concurrently -> 1 invoice, 1 payment_event
        var stripeBody = JsonSerializer.Serialize(new
        {
            id = $"evt_stripe_{Guid.NewGuid():N}",
            type = "invoice.paid",
            created = 1700000200,
            data = new
            {
                @object = new
                {
                    tenant_id = tenantId.ToString(),
                    subscription_id = "sub_stripe_1",
                    plan_code = "professional",
                    status = "Active",
                    subscription_version = 2,
                    amount_cents = 9900,
                    currency = "USD",
                    invoice_id = "in_1"
                }
            }
        });
        var stripeSig = SignStripe(stripeBody);

        var replayTasks = Enumerable.Range(0, 3).Select(_ =>
        {
            var req = new HttpRequestMessage(HttpMethod.Post, "/api/v1/webhooks/billing/stripe")
            {
                Content = new StringContent(stripeBody, Encoding.UTF8, "application/json")
            };
            req.Headers.Add("Stripe-Signature", stripeSig);
            return client.SendAsync(req);
        });
        var responses = await Task.WhenAll(replayTasks);
        responses.All(r => r.StatusCode == HttpStatusCode.OK).ShouldBeTrue();

        // 2. Out-of-Order: Deliver delayed Razorpay event (T=100, PastDue, v1) -> MUST be IgnoredStale
        var staleBody = JsonSerializer.Serialize(new
        {
            id = $"evt_rzp_stale_{Guid.NewGuid():N}",
            @event = "subscription.updated",
            created_at = 1700000100,
            payload = new
            {
                tenant_id = tenantId.ToString(),
                subscription_id = "sub_stripe_1",
                status = "PastDue",
                subscription_version = 1
            }
        });
        var staleReq = new HttpRequestMessage(HttpMethod.Post, "/api/v1/webhooks/billing/razorpay")
        {
            Content = new StringContent(staleBody, Encoding.UTF8, "application/json")
        };
        staleReq.Headers.Add("X-Razorpay-Signature", SignRazorpay(staleBody));
        var staleResp = await client.SendAsync(staleReq);
        staleResp.StatusCode.ShouldBe(HttpStatusCode.OK);
        var staleJson = await staleResp.Content.ReadFromJsonAsync<JsonElement>();
        staleJson.GetProperty("status").GetString().ShouldBe("IgnoredStale");

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var tc = scope.ServiceProvider.GetRequiredService<SaaS.SharedKernel.TenantContext>();
            tc.EnableBypassRls();
            await using var tx = await db.Database.BeginTransactionAsync();
            var sub = await db.Subscriptions.FirstAsync(s => s.TenantId == tenantId);
            sub.Status.ShouldBe(SubscriptionStatus.Active);
            var invCount = await db.Invoices.CountAsync(i => i.TenantId == tenantId);
            invCount.ShouldBe(1);
            await tx.CommitAsync();
            tc.ClearBypassRls();
        }

        // 3. Transaction Failure & Retry: Invalid payload (no tenant / bad json) fails cleanly, valid retry succeeds
        var retryEventId = $"evt_stripe_retry_{Guid.NewGuid():N}";
        var badBody = "{invalid-json";
        var badReq = new HttpRequestMessage(HttpMethod.Post, "/api/v1/webhooks/billing/stripe")
        {
            Content = new StringContent(badBody, Encoding.UTF8, "application/json")
        };
        badReq.Headers.Add("Stripe-Signature", SignStripe(badBody));
        var badResp = await client.SendAsync(badReq);
        badResp.StatusCode.ShouldBe(HttpStatusCode.InternalServerError);

        var goodRetryBody = JsonSerializer.Serialize(new
        {
            id = retryEventId,
            type = "subscription.updated",
            created = 1700000300,
            data = new
            {
                @object = new
                {
                    tenant_id = tenantId.ToString(),
                    subscription_id = "sub_stripe_1",
                    status = "Active",
                    subscription_version = 3
                }
            }
        });
        var goodReq = new HttpRequestMessage(HttpMethod.Post, "/api/v1/webhooks/billing/stripe")
        {
            Content = new StringContent(goodRetryBody, Encoding.UTF8, "application/json")
        };
        goodReq.Headers.Add("Stripe-Signature", SignStripe(goodRetryBody));
        var goodResp = await client.SendAsync(goodReq);
        goodResp.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task R2_04_05_06_Atomic_Quota_Concurrency_Flag_Independence_And_CrossTenant_Isolation()
    {
        await using var factory = new Release1ApiFactory(_postgres);
        var client = factory.CreateClient();

        async Task<(Guid UserId, string Token)> CreateUserAsync(string email)
        {
            using var scope = factory.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var tokenSvc = scope.ServiceProvider.GetRequiredService<TokenService>();
            var u = new User
            {
                Email = email,
                NormalizedEmail = email.ToUpperInvariant(),
                EmailVerified = true,
                Status = UserStatus.Active
            };
            u.PasswordHash = tokenSvc.HashPassword(u, "P@ssword123!");
            db.Users.Add(u);
            db.UserProfiles.Add(new SaaS.Api.Modules.Users.Domain.UserProfile { UserId = u.Id, FirstName = "A", LastName = "B" });
            await db.SaveChangesAsync();
            return (u.Id, tokenSvc.CreateAccessToken(u));
        }

        var (ownerAId, ownerAToken) = await CreateUserAsync($"r2ownera-{Guid.NewGuid():N}@test.local");
        var (ownerBId, ownerBToken) = await CreateUserAsync($"r2ownerb-{Guid.NewGuid():N}@test.local");
        var (viewerAId, viewerAToken) = await CreateUserAsync($"r2viewera-{Guid.NewGuid():N}@test.local");

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", ownerAToken);
        var orgAResp = await client.PostAsJsonAsync("/api/v1/organizations", new { name = "Quota Org A", slug = $"qa-{Guid.NewGuid():N}"[..20] });
        var orgAId = (await orgAResp.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", ownerBToken);
        var orgBResp = await client.PostAsJsonAsync("/api/v1/organizations", new { name = "Quota Org B", slug = $"qb-{Guid.NewGuid():N}"[..20] });
        var orgBId = (await orgBResp.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();

        // Seed UsageCounter for Org A with 2 seats remaining (current=1, limit=3 on Free plan)
        // Also seed Viewer membership, Invoice, Notification for Org B, and enable feature flag for Org A
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var tc = scope.ServiceProvider.GetRequiredService<SaaS.SharedKernel.TenantContext>();
            tc.EnableBypassRls();
            await using var tx = await db.Database.BeginTransactionAsync();

            db.UsageCounters.Add(new UsageCounter
            {
                TenantId = orgAId,
                MetricKey = "users",
                PeriodStart = DateTimeOffset.UtcNow.AddDays(-1),
                PeriodEnd = DateTimeOffset.UtcNow.AddDays(29),
                CurrentValue = 1,
                LimitValue = 3
            });

            var viewerRole = await db.Roles.FirstAsync(r => r.TenantId == orgAId && r.Name == "Viewer");
            var viewerMem = new SaaS.Api.Modules.Memberships.Domain.OrganizationMembership
            {
                TenantId = orgAId,
                UserId = viewerAId
            };
            db.OrganizationMemberships.Add(viewerMem);
            db.MembershipRoles.Add(new SaaS.Api.Modules.RBAC.Domain.MembershipRole
            {
                TenantId = orgAId,
                MembershipId = viewerMem.Id,
                RoleId = viewerRole.Id,
                AssignedByUserId = ownerAId
            });

            db.FeatureFlags.Add(new FeatureFlag { Key = "billing.beta_portal", Name = "Beta Billing Portal", GlobalDefaultEnabled = true });
            db.FeatureFlagRules.Add(new FeatureFlagRule { TenantId = orgAId, FlagKey = "billing.beta_portal", IsEnabled = true });

            var subB = new Subscription { TenantId = orgBId, PlanId = (await db.Plans.FirstAsync(p => p.Code == "free")).Id };
            db.Subscriptions.Add(subB);
            db.Invoices.Add(new Invoice { TenantId = orgBId, SubscriptionId = subB.Id, InvoiceNumber = "INV-B-0001", AmountCents = 5000 });
            db.Notifications.Add(new Notification { TenantId = orgBId, Title = "Secret B", Body = "Tenant B Only" });

            await db.SaveChangesAsync();
            await tx.CommitAsync();
            tc.ClearBypassRls();
        }

        // 4. Atomic Quota Concurrency: 10 parallel invite requests when 2 seats remain -> exactly 2 succeed, 8 fail with 402
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", ownerAToken);
        var rolesJson = await client.GetFromJsonAsync<JsonElement>($"/api/v1/organizations/{orgAId}/roles");
        var memberRoleId = rolesJson.EnumerateArray().First(r => r.GetProperty("name").GetString() == "Member").GetProperty("id").GetGuid();

        var inviteTasks = Enumerable.Range(0, 10).Select(i =>
        {
            var c = factory.CreateClient();
            c.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", ownerAToken);
            return c.PostAsJsonAsync($"/api/v1/organizations/{orgAId}/invitations", new
            {
                email = $"seat{i}-{Guid.NewGuid():N}@test.local",
                roleId = memberRoleId
            });
        });
        var inviteResults = await Task.WhenAll(inviteTasks);
        inviteResults.Count(r => r.StatusCode == HttpStatusCode.Created).ShouldBe(2);
        inviteResults.Count(r => r.StatusCode == HttpStatusCode.PaymentRequired).ShouldBe(8);

        // 5. Feature Flag Independence: Viewer has flag enabled, but lacks billing.manage -> 403 Forbidden
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", viewerAToken);
        var flagCheck = await client.GetAsync($"/api/v1/organizations/{orgAId}/feature-flags/billing.beta_portal");
        flagCheck.StatusCode.ShouldBe(HttpStatusCode.OK);
        var portalAttempt = await client.PostAsJsonAsync($"/api/v1/organizations/{orgAId}/billing/portal", new { returnUrl = "http://localhost:3000" });
        portalAttempt.StatusCode.ShouldBe(HttpStatusCode.Forbidden);

        // 6. Cross-Tenant Isolation: Owner A cannot view Org B's invoices, usage counters, or notifications
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", ownerAToken);
        (await client.GetAsync($"/api/v1/organizations/{orgBId}/billing/invoices")).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await client.GetAsync($"/api/v1/organizations/{orgBId}/usage/counters")).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await client.GetAsync($"/api/v1/organizations/{orgBId}/notifications")).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }
}
