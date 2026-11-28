using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using SaaS.Api.Infrastructure.Persistence;
using SaaS.Api.Modules.Auth.Domain;
using SaaS.Api.Modules.Auth.Infrastructure;
using SaaS.Api.Modules.Memberships.Domain;
using SaaS.Api.Modules.Organizations.Domain;
using SaaS.Api.Modules.RBAC.Domain;
using Shouldly;

namespace SaaS.IntegrationTests;

public sealed class Release1RlsAndSecurityTests : IClassFixture<PostgresFixture>
{
    private readonly PostgresFixture _postgres;

    public Release1RlsAndSecurityTests(PostgresFixture postgres)
    {
        _postgres = postgres;
    }

    private string AppUserConnectionString => new NpgsqlConnectionStringBuilder(_postgres.ConnectionString)
    {
        Username = "saas_app_user",
        Password = "app_user_dev_password"
    }.ConnectionString;

    [Fact]
    public async Task AT02_And_AT03_Rls_Should_Fail_Closed_And_Isolate_Tenants_Under_SaasAppUser()
    {
        // Seed Tenant A and Tenant B using migrator (owner)
        var tenantA = Guid.CreateVersion7();
        var tenantB = Guid.CreateVersion7();
        var ownerA = Guid.CreateVersion7();
        var ownerB = Guid.CreateVersion7();

        await using (var migratorConn = new NpgsqlConnection(_postgres.ConnectionString))
        {
            await migratorConn.OpenAsync();
            await using var cmd = migratorConn.CreateCommand();
            cmd.CommandText =
                """
                INSERT INTO users (id, email, normalized_email, password_hash, email_verified, status, failed_login_count, is_platform_admin, created_at, updated_at)
                VALUES
                    (@uA, 'ownera@test.local', 'OWNERA@TEST.LOCAL', 'hash', true, 'Active', 0, false, NOW(), NOW()),
                    (@uB, 'ownerb@test.local', 'OWNERB@TEST.LOCAL', 'hash', true, 'Active', 0, false, NOW(), NOW());

                INSERT INTO organizations (id, name, slug, status, settings, created_by_user_id, created_at, updated_at)
                VALUES
                    (@tA, 'Tenant A', @slugA, 'Active', '{}', @uA, NOW(), NOW()),
                    (@tB, 'Tenant B', @slugB, 'Active', '{}', @uB, NOW(), NOW());

                INSERT INTO tenant_scopes (id, tenant_id, scope_type, name, code, path, depth, is_archived, created_at, updated_at)
                VALUES
                    (@sA, @tA, 'Project', 'Scope A', 'SA', '/a/', 0, false, NOW(), NOW()),
                    (@sB, @tB, 'Project', 'Scope B', 'SB', '/b/', 0, false, NOW(), NOW());
                """;
            cmd.Parameters.AddWithValue("uA", ownerA);
            cmd.Parameters.AddWithValue("uB", ownerB);
            cmd.Parameters.AddWithValue("tA", tenantA);
            cmd.Parameters.AddWithValue("tB", tenantB);
            cmd.Parameters.AddWithValue("slugA", $"tenant-a-{tenantA:N}");
            cmd.Parameters.AddWithValue("slugB", $"tenant-b-{tenantB:N}");
            cmd.Parameters.AddWithValue("sA", Guid.CreateVersion7());
            cmd.Parameters.AddWithValue("sB", Guid.CreateVersion7());
            await cmd.ExecuteNonQueryAsync();
        }

        // Connect as non-superuser saas_app_user
        await using var appConn = new NpgsqlConnection(AppUserConnectionString);
        await appConn.OpenAsync();

        // 1. AT-02: Unset app.current_tenant_id MUST return 0 rows
        await using (var cmd = appConn.CreateCommand())
        {
            cmd.CommandText = "SELECT COUNT(*) FROM tenant_scopes WHERE tenant_id = @tA OR tenant_id = @tB;";
            cmd.Parameters.AddWithValue("tA", tenantA);
            cmd.Parameters.AddWithValue("tB", tenantB);
            var count = Convert.ToInt64(await cmd.ExecuteScalarAsync());
            count.ShouldBe(0L);
        }

        // 2. AT-02: Unset app.current_tenant_id MUST reject inserts (42501 RLS violation)
        await using (var cmd = appConn.CreateCommand())
        {
            cmd.CommandText =
                """
                INSERT INTO tenant_scopes (id, tenant_id, scope_type, name, code, path, depth, is_archived, created_at, updated_at)
                VALUES (@id, @tA, 'Project', 'FailClosed', 'FC', '/fc/', 0, false, NOW(), NOW());
                """;
            cmd.Parameters.AddWithValue("id", Guid.CreateVersion7());
            cmd.Parameters.AddWithValue("tA", tenantA);
            var ex = await Should.ThrowAsync<PostgresException>(() => cmd.ExecuteNonQueryAsync());
            ex.SqlState.ShouldBe("42501");
        }

        // 3. AT-03: Set app.current_tenant_id = TenantA -> sees ONLY TenantA, cannot read/update/delete TenantB
        await using var tx = await appConn.BeginTransactionAsync();
        await using (var setCmd = appConn.CreateCommand())
        {
            setCmd.Transaction = tx;
            setCmd.CommandText = "SELECT set_config('app.current_tenant_id', @tid, true);";
            setCmd.Parameters.AddWithValue("tid", tenantA.ToString());
            await setCmd.ExecuteNonQueryAsync();
        }

        await using (var readACmd = appConn.CreateCommand())
        {
            readACmd.Transaction = tx;
            readACmd.CommandText = "SELECT COUNT(*) FROM tenant_scopes WHERE tenant_id = @tA;";
            readACmd.Parameters.AddWithValue("tA", tenantA);
            Convert.ToInt64(await readACmd.ExecuteScalarAsync()).ShouldBe(1L);
        }

        await using (var readBCmd = appConn.CreateCommand())
        {
            readBCmd.Transaction = tx;
            readBCmd.CommandText = "SELECT COUNT(*) FROM tenant_scopes WHERE tenant_id = @tB;";
            readBCmd.Parameters.AddWithValue("tB", tenantB);
            Convert.ToInt64(await readBCmd.ExecuteScalarAsync()).ShouldBe(0L);
        }

        await using (var updateBCmd = appConn.CreateCommand())
        {
            updateBCmd.Transaction = tx;
            updateBCmd.CommandText = "UPDATE tenant_scopes SET name = 'Hacked' WHERE tenant_id = @tB;";
            updateBCmd.Parameters.AddWithValue("tB", tenantB);
            (await updateBCmd.ExecuteNonQueryAsync()).ShouldBe(0);
        }

        await tx.CommitAsync();
    }

    [Fact]
    public async Task AT04_Through_AT09_Security_And_Lifecycle_Invariants_Should_Enforce_Fail_Closed()
    {
        await using var factory = new Release1ApiFactory(_postgres);
        var client = factory.CreateClient();

        // Helper to create & verify a user directly via factory scope
        async Task<(Guid UserId, string AccessToken, CookieContainer Cookies)> CreateAndLoginUserAsync(string email, bool isPlatformAdmin = false)
        {
            Guid userId;
            using (var scope = factory.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                var tokenSvc = scope.ServiceProvider.GetRequiredService<TokenService>();
                var user = new User
                {
                    Email = email,
                    NormalizedEmail = email.ToUpperInvariant(),
                    EmailVerified = true,
                    Status = UserStatus.Active,
                    IsPlatformAdmin = isPlatformAdmin,
                    PlatformRole = isPlatformAdmin ? "PlatformSuperAdmin" : null
                };
                user.PasswordHash = tokenSvc.HashPassword(user, "P@ssword123!");
                db.Users.Add(user);
                db.UserProfiles.Add(new SaaS.Api.Modules.Users.Domain.UserProfile
                {
                    UserId = user.Id,
                    FirstName = "Test",
                    LastName = "User"
                });
                await db.SaveChangesAsync();
                userId = user.Id;
            }

            var loginResp = await client.PostAsJsonAsync("/api/v1/auth/login", new { email, password = "P@ssword123!" });
            loginResp.StatusCode.ShouldBe(HttpStatusCode.OK);
            var json = await loginResp.Content.ReadFromJsonAsync<JsonElement>();
            var accessToken = json.GetProperty("accessToken").GetString()!;

            var cookies = new CookieContainer();
            if (loginResp.Headers.TryGetValues("Set-Cookie", out var setCookies))
            {
                foreach (var c in setCookies)
                    cookies.SetCookies(new Uri("http://localhost/api/v1/auth"), c);
            }

            return (userId, accessToken, cookies);
        }

        var (ownerId, ownerToken, ownerCookies) = await CreateAndLoginUserAsync($"owner-{Guid.NewGuid():N}@test.local", isPlatformAdmin: true);
        var (memberId, memberToken, _) = await CreateAndLoginUserAsync($"member-{Guid.NewGuid():N}@test.local");
        var (_, otherToken, _) = await CreateAndLoginUserAsync($"other-{Guid.NewGuid():N}@test.local");

        // AT-04: Refresh token rotation + reuse detection
        var originalCookieHeader = ownerCookies.GetCookieHeader(new Uri("http://localhost/api/v1/auth"));
        using var refreshClient = factory.CreateClient();
        refreshClient.DefaultRequestHeaders.Add("X-CSRF-Protection", "1");
        refreshClient.DefaultRequestHeaders.Add("Cookie", originalCookieHeader);

        var rotate1 = await refreshClient.PostAsync("/api/v1/auth/refresh", null);
        rotate1.StatusCode.ShouldBe(HttpStatusCode.OK);

        var rotatedCookies = new CookieContainer();
        if (rotate1.Headers.TryGetValues("Set-Cookie", out var rotatedSetCookies))
        {
            foreach (var c in rotatedSetCookies)
                rotatedCookies.SetCookies(new Uri("http://localhost/api/v1/auth"), c);
        }
        var rotatedCookieHeader = rotatedCookies.GetCookieHeader(new Uri("http://localhost/api/v1/auth"));

        // Replay the OLD refresh token -> MUST fail with 401 and revoke token family
        using var replayClient = factory.CreateClient();
        replayClient.DefaultRequestHeaders.Add("X-CSRF-Protection", "1");
        replayClient.DefaultRequestHeaders.Add("Cookie", originalCookieHeader);
        var replayResp = await replayClient.PostAsync("/api/v1/auth/refresh", null);
        replayResp.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);

        // Even the newly rotated token is now revoked because the family was compromised
        using var afterReplayClient = factory.CreateClient();
        afterReplayClient.DefaultRequestHeaders.Add("X-CSRF-Protection", "1");
        afterReplayClient.DefaultRequestHeaders.Add("Cookie", rotatedCookieHeader);
        var afterReplayResp = await afterReplayClient.PostAsync("/api/v1/auth/refresh", null);
        afterReplayResp.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);

        // Create Org as owner
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", ownerToken);
        var orgResp = await client.PostAsJsonAsync("/api/v1/organizations", new
        {
            name = "Acme Corp",
            slug = $"acme-{Guid.NewGuid():N}"[..20]
        });
        orgResp.StatusCode.ShouldBe(HttpStatusCode.Created);
        var orgJson = await orgResp.Content.ReadFromJsonAsync<JsonElement>();
        var orgId = orgJson.GetProperty("id").GetGuid();

        // Get roles
        var rolesResp = await client.GetFromJsonAsync<JsonElement>($"/api/v1/organizations/{orgId}/roles");
        var roles = rolesResp.EnumerateArray().ToList();
        var ownerRoleId = roles.First(r => r.GetProperty("name").GetString() == "OrganizationOwner").GetProperty("id").GetGuid();
        var memberRoleId = roles.First(r => r.GetProperty("name").GetString() == "Member").GetProperty("id").GetGuid();

        // AT-06: Last-owner protection (owner cannot demote themselves when they are the only owner)
        var membersResp = await client.GetFromJsonAsync<JsonElement>($"/api/v1/organizations/{orgId}/members?page=1&pageSize=25");
        var ownerMembershipId = membersResp.GetProperty("items")[0].GetProperty("membershipId").GetGuid();

        var demoteResp = await client.PutAsJsonAsync(
            $"/api/v1/organizations/{orgId}/members/{ownerMembershipId}/roles",
            new { assignments = new[] { new { roleId = memberRoleId, scopeId = (Guid?)null } } });
        demoteResp.StatusCode.ShouldBe(HttpStatusCode.Conflict);

        // Invite member
        string memberEmail;
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            memberEmail = (await db.Users.FirstAsync(u => u.Id == memberId)).Email;
        }

        // Seed a known invitation token to test AT-05 (replay + wrong email)
        var rawInvToken = TokenService.GenerateOpaqueToken(32);
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var tc = scope.ServiceProvider.GetRequiredService<SaaS.SharedKernel.TenantContext>();
            tc.EnableBypassRls();
            await using var tx = await db.Database.BeginTransactionAsync();
            db.Invitations.Add(new Invitation
            {
                TenantId = orgId,
                Email = memberEmail,
                NormalizedEmail = memberEmail.ToUpperInvariant(),
                RoleId = memberRoleId,
                TokenHash = TokenService.HashToken(rawInvToken),
                Status = InvitationStatus.Pending,
                InvitedByUserId = ownerId,
                ExpiresAt = DateTimeOffset.UtcNow.AddDays(7)
            });
            await db.SaveChangesAsync();
            await tx.CommitAsync();
            tc.ClearBypassRls();
        }

        // AT-05: Wrong email user cannot accept invitation
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", otherToken);
        var wrongUserAccept = await client.PostAsJsonAsync("/api/v1/invitations/accept", new { token = rawInvToken });
        wrongUserAccept.StatusCode.ShouldBe(HttpStatusCode.Forbidden);

        // Accept as intended member
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", memberToken);
        var acceptOk = await client.PostAsJsonAsync("/api/v1/invitations/accept", new { token = rawInvToken });
        acceptOk.StatusCode.ShouldBe(HttpStatusCode.OK);
        var acceptJson = await acceptOk.Content.ReadFromJsonAsync<JsonElement>();
        var memberMembershipId = acceptJson.GetProperty("membershipId").GetGuid();

        // AT-05: Replay same invitation -> 409 Conflict
        var acceptReplay = await client.PostAsJsonAsync("/api/v1/invitations/accept", new { token = rawInvToken });
        acceptReplay.StatusCode.ShouldBe(HttpStatusCode.Conflict);

        // AT-07: Member cannot create a custom role with roles.manage (privilege escalation denied)
        var escalateResp = await client.PostAsJsonAsync(
            $"/api/v1/organizations/{orgId}/roles",
            new { name = "Escalated", permissionKeys = new[] { "roles.manage" } });
        escalateResp.StatusCode.ShouldBe(HttpStatusCode.Forbidden);

        // AT-08: Owner removes member -> member immediately loses access
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", ownerToken);
        var removeResp = await client.DeleteAsync($"/api/v1/organizations/{orgId}/members/{memberMembershipId}");
        removeResp.StatusCode.ShouldBe(HttpStatusCode.NoContent);

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", memberToken);
        var memberReadAfterRemoval = await client.GetAsync($"/api/v1/organizations/{orgId}");
        memberReadAfterRemoval.StatusCode.ShouldBe(HttpStatusCode.Forbidden);

        // AT-09: Suspend organization -> mutating endpoints return 403 org.suspended
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", ownerToken);
        var suspendResp = await client.PatchAsJsonAsync(
            $"/api/v1/platform/organizations/{orgId}/status",
            new { status = "Suspended", reason = "Compliance hold" });
        suspendResp.StatusCode.ShouldBe(HttpStatusCode.OK);

        var mutateWhileSuspended = await client.PostAsJsonAsync(
            $"/api/v1/organizations/{orgId}/scopes",
            new { scopeType = "Project", name = "Blocked", code = "BLK" });
        mutateWhileSuspended.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }
}
