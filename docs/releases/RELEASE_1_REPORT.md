# Release 1 Verification Report — Tenant Foundation

**Date:** 2026-11-28  
**Phase:** Phase 2 (`P2_RELEASE_1_BUILD_PROMPT.md`)  
**Scope:** Release 1 (Auth, Users, Organizations, Hierarchical Sub-Scopes, Memberships, Invitations, RBAC, PostgreSQL RLS, Partitioned Audit Logs, Next.js 16 Tenant-Switching UI)

---

## 1. Implemented Modules & Files

- **SharedKernel (`backend/src/SaaS.SharedKernel/`):** `ITenantContext`, `TenantContext`, `Result<T>`, `PagedResponse<T>`, `PermissionCatalog` (17 `module.action` permissions), `RequirePermissionAttribute`, `CryptoTokens`, `IntegrationEvents`, `IHasTenantId`, `IHasOptionalScopeId`.
- **Core Infrastructure (`backend/src/SaaS.Api/Infrastructure/`):**
  - `Persistence/AppDbContext.cs`, `Persistence/TenantTransactionInterceptor.cs` (`SET LOCAL app.current_user_id`, `app.current_tenant_id`, `app.bypass_rls`), `Persistence/DatabaseMigrator.cs`
  - `Persistence/Migrations/20261128133640_InitialRelease1.cs` & `20261128191000_AddRelease1RlsPolicies.cs` (`FORCE ROW LEVEL SECURITY` on Tier 2 & Tier 3 tables)
  - `Security/TenantResolutionMiddleware.cs`, `Security/CsrfProtectionMiddleware.cs`, `Security/EndpointPermissionExtensions.cs`
  - `Web/GlobalExceptionHandler.cs` (RFC 9457), `Web/ResultExtensions.cs`, `Email/SmtpEmailSender.cs` (Wolverine outbox Mailpit/SMTP handler)
- **Backend Modules (`backend/src/SaaS.Api/Modules/`):**
  - `Auth` (`AuthEndpoints`, `TokenService`, `AuthPasswordService`, `IAuthPasswordService`)
  - `Users` (`UsersEndpoints`, `UserProfile`)
  - `Organizations` (`OrganizationsEndpoints`, `ScopesEndpoints`, `TenantSequenceService`)
  - `Memberships` (`MembersAndInvitationsEndpoints`, `OrganizationMembership`, `Invitation`)
  - `RBAC` (`RbacEndpoints`, `PermissionSyncService`, `Role`, `RolePermission`, `MembershipRole`)
  - `AuditLogs` (`AuditLogsEndpoints`, `AuditLogHandler`, `AuditLog`)
- **Frontend (`frontend/src/`):**
  - `stores/tenant-store.ts`, `lib/api-client.ts`, `hooks/use-tenant-query.ts` (`useTenantQuery`, `useTenantMutation`, `useSwitchOrganization`), `components/can.tsx`
  - `(auth)/`: `login`, `signup`, `verify-email`, `forgot-password`, `reset-password`, `mfa-challenge`
  - `(public)/invitations/accept`
  - `(dashboard)/`: `onboarding`, `orgs/[orgId]` (`layout`, `page`, `members`, `roles`, `scopes`, `settings`, `audit-logs`), `account/security`

---

## 2. Verification Gate Results

| Check / Command | Status | Observed Output |
| :--- | :---: | :--- |
| `dotnet build backend/` | **PASS** | 0 Warnings, 0 Errors |
| `dotnet test backend/tests/SaaS.ArchitectureTests` | **PASS** | 3/3 passed (`SharedKernel` isolation, `Domain` isolation, cross-module `Infrastructure`/`Endpoints` isolation) |
| `dotnet test backend/tests/SaaS.IntegrationTests` | **PASS** | 2/2 passed against Testcontainers `postgres:18-alpine` as `saas_app_user` (`AT-02` through `AT-09`) |
| `pnpm --dir frontend typecheck` | **PASS** | `tsc --noEmit` exited 0 |
| `pnpm --dir frontend lint` | **PASS** | `eslint .` exited 0 |
| `pnpm --dir frontend build` | **PASS** | Next.js 16.4.6 (Turbopack) compiled 12/12 routes |
| `pnpm --dir frontend test` | **PASS** | Vitest 1/1 passed (`use-tenant-query.test.ts`) |
| `pnpm --dir frontend exec playwright test` | **PASS** | Playwright 1/1 passed (`AT-11`: In-flight Org A response after switch to Org B discarded cleanly) |
| `docker compose -f infra/docker-compose.yml up -d` + `/health/ready` | **OPEN** | Host ports `5432` (PostgreSQL) and `6379` (Redis/Valkey) are occupied by existing host services, and `minio/minio:latest` returned pull access denied on Docker Hub. Full PostgreSQL 18 + RLS + API verification ran via Testcontainers in `SaaS.IntegrationTests`. |

---

## 3. Acceptance Criteria Matrix

| ID | Criterion | Status | Verified By |
| :--- | :--- | :---: | :--- |
| `AT-01` | NetArchTest module boundary & domain isolation | **PASS** | `SaaS.ArchitectureTests` |
| `AT-02` | Fail-closed RLS with unset `app.current_tenant_id` (`saas_app_user`) | **PASS** | `SaaS.IntegrationTests` |
| `AT-03` | Cross-tenant read/update isolation (`saas_app_user`) | **PASS** | `SaaS.IntegrationTests` |
| `AT-04` | Refresh token rotation & reuse detection (family revocation) | **PASS** | `SaaS.IntegrationTests` |
| `AT-05` | Single-use invitation replay & wrong-email protection | **PASS** | `SaaS.IntegrationTests` |
| `AT-06` | Last `OrganizationOwner` demotion/removal protection | **PASS** | `SaaS.IntegrationTests` |
| `AT-07` | Anti-privilege-escalation enforcement | **PASS** | `SaaS.IntegrationTests` |
| `AT-08` | Removed member immediately loses access | **PASS** | `SaaS.IntegrationTests` |
| `AT-09` | Suspended organization blocks mutating endpoints | **PASS** | `SaaS.IntegrationTests` |
| `AT-11` | In-flight tenant switch race test (slow Org A after switch to Org B) | **PASS** | Playwright E2E + Vitest |
