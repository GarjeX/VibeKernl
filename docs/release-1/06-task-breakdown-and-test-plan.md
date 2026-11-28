# Release 1 Task Breakdown & Acceptance Test Plan

**Target Phase:** Phase 2 (`P2_RELEASE_1_BUILD_PROMPT.md`)

---

## 1. Ordered Phase 2 Implementation Checklist

1. **SharedKernel & Core Infrastructure:**
   - Implement `ITenantContext`, `TenantContext`, `TenantResolutionMiddleware` (7-step pipeline), and `TenantTransactionInterceptor` (`SET LOCAL app.current_tenant_id` / `app.current_user_id`).
   - Configure `GlobalExceptionHandler` (RFC 9457 `ProblemDetails`), Serilog enrichment (`TraceId`, `TenantId`, `UserId`), OpenTelemetry, and tiered rate limiting.
   - Configure WolverineFX PostgreSQL durable outbox and `PermissionCatalog` startup sync.
2. **Backend Modules (`backend/src/Modules/`):**
   - `Auth`: Identity + OpenIddict, signup, email verification (Mailpit), password reset, login/lockout, rotating `HttpOnly` refresh cookies with family reuse detection, TOTP MFA + backup codes.
   - `Users`: Profile CRUD, password change, active session list & revocation, soft-delete lifecycle.
   - `Organizations`: Org CRUD, `tenant_scopes` hierarchy (`path` & `depth`), `tenant_sequences` atomic incrementer, platform suspension/reactivation endpoint.
   - `Memberships`: Membership listing/removal, single-use expiring `invitations` (SHA-256 token hash + Wolverine outbox email + replay protection).
   - `RBAC`: `PermissionCatalog`, system role seeding, custom role CRUD, scoped role assignments, `[RequirePermission]`, anti-escalation, last-owner protection.
   - `AuditLogs`: Partitioned `audit_logs` table, Wolverine outbox audit consumer, paginated query API.
3. **Database Migrations & RLS:**
   - EF Core initial Release 1 migration + `FORCE ROW LEVEL SECURITY` SQL across Tier 2 & Tier 3 tables, verified under `saas_app_user`.
4. **Frontend (`frontend/`):**
   - OpenAPI TypeScript generation (`pnpm api:generate`) + `openapi-fetch` client with auto-refresh & `X-CSRF-Protection: 1`.
   - `useTenantStore`, `useTenantQuery`, `useTenantMutation` (with `requestOrgId` in-flight isolation).
   - `(auth)` and `(dashboard)` screens + `<Can permission="...">` guard.
5. **Automated Test Suites & Release Gate:**
   - Architecture tests, Testcontainers PostgreSQL RLS tests, Vitest unit tests, Playwright E2E suite, and `docs/releases/RELEASE_1_REPORT.md`.

---

## 2. Acceptance Test Matrix (Mandatory for Release 1 Gate)

| ID | Category | Test Case | Expected Result | Suite |
| :--- | :--- | :--- | :--- | :--- |
| `AT-01` | Architecture | No cross-module internal `Domain`/`Infrastructure` references; all tenant entities implement `IHasTenantId` | Pass | `SaaS.ArchitectureTests` |
| `AT-02` | RLS Isolation | Query tenant tables as `saas_app_user` with unset `app.current_tenant_id` | Returns 0 rows; inserts fail (`42501`) | `SaaS.IntegrationTests` |
| `AT-03` | RLS Isolation | Tenant A attempts read/update/delete/audit-log export of Tenant B records | 0 rows / `403` / `404` | `SaaS.IntegrationTests` |
| `AT-04` | Auth Security | Present a previously rotated refresh token (reuse attack) | Entire `token_family_id` revoked; `401` | `SaaS.IntegrationTests` |
| `AT-05` | Invitations | Accept same invitation twice, expired token, or wrong-email user | Rejected (`409` / `400` / `403`) | `SaaS.IntegrationTests` |
| `AT-06` | RBAC | Last `OrganizationOwner` removal or demotion | Blocked (`409 rbac.last_owner_protected`) | `SaaS.IntegrationTests` |
| `AT-07` | RBAC | Actor assigns or creates role with permission they do not hold | Blocked (`403 rbac.privilege_escalation_denied`) | `SaaS.IntegrationTests` |
| `AT-08` | Lifecycle | Removed member or revoked role makes subsequent API request | Immediately denied (`403`) | `SaaS.IntegrationTests` |
| `AT-09` | Lifecycle | Mutating request against `Suspended` organization | Blocked (`403 org.suspended`) | `SaaS.IntegrationTests` |
| `AT-10` | E2E Happy Path | Signup -> Login -> Create Org -> Invite -> Accept -> Switch Org -> RBAC -> Audit Logs | All assertions pass | Playwright E2E |
| `AT-11` | In-Flight Race | Slow Org A request completes *after* switching to Org B (cancellation disabled) | Org B UI & cache uncorrupted | Playwright E2E + Vitest |
