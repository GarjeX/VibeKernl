# PHASE 2 (P2): Release 1 Implementation & Verification Gates (Tenant Foundation)

## Role & Objective
Act as a Senior Full-Stack Engineer, Database Engineer, and Application Security Engineer.
Read `@AGENTS.md`, `@docs/MASTER_REFERENCE_SPEC.md`, all approved design documents in `@docs/release-1/`, and invoke the relevant skills (`postgres-rls-efcore`, `modular-monolith-slice`, `nextjs-tenant-switching`).

Your objective in **Phase 2** is to implement **Release 1 (Tenant Foundation)** end-to-end, write comprehensive automated tests (Unit, Architecture, Testcontainers Integration, and Playwright E2E), execute every verification gate, and produce the Release 1 Verification Report.

**Strict Scope Guardrail:** Implement **ONLY Release 1**. Do **NOT** implement Stripe/Razorpay billing, usage quotas, feature flags, third-party integrations, webhooks, or the Super Admin UI dashboard yet.

---

## 1. Backend Implementation Tasks (.NET 10 Modular Monolith)

1. **SharedKernel & Multi-Tenant Infrastructure:**
   - Implement `ITenantContext` (resolved per HTTP request) and `TenantResolutionMiddleware` / endpoint filter following the 7-step Tenant Resolution Pipeline.
   - Implement EF Core `TenantTransactionInterceptor` executing `SET LOCAL app.current_tenant_id` and `SET LOCAL app.current_user_id` inside explicit transactions.
   - Implement RFC 9457 `GlobalExceptionHandler` (`IExceptionHandler`), Serilog structured logging with `TraceId`, `TenantId`, `UserId` enrichment, and OpenTelemetry tracing.
   - Implement tiered rate limiting (`Per-IP` on auth endpoints, `Per-User`/`Per-Tenant` on API endpoints).

2. **Modules to Implement (`backend/src/Modules/`):**
   - **`Auth`:** ASP.NET Core Identity + OpenIddict token issuance, `HttpOnly` Secure refresh token rotation with reuse detection (revoking token family on replay), signup, email verification (via Mailpit in dev), password reset, TOTP MFA + recovery codes, failed login tracking & account lockout.
   - **`Users`:** Profile CRUD (`firstName`, `lastName`, `phone`, `avatarUrl`, `jobTitle`, `department`, `timezone`, `language`), password change, active sessions list & individual/global session revocation, soft-delete account lifecycle.
   - **`Organizations` & `Scopes`:** Create org (auto-assigns creator as `OrganizationOwner`), update org settings/slug, list user's orgs, hierarchical `tenant_scopes` CRUD (creating/nesting sub-scopes), org suspension & reactivation (platform-privileged endpoint/CLI command), and atomic `tenant_sequences` generator.
   - **`Memberships` & `Invitations`:** Cryptographically random single-use expiring invitation tokens (stored as SHA-256 hashes), Wolverine outbox email dispatch, accept/reject/resend/cancel invitation flows, replay protection, member listing with pagination/search/filtering, member removal.
   - **`RBAC`:** Code-defined `PermissionCatalog` synced on startup, default system roles seeding, custom role creation/editing/deletion, role assignment at org level (`scope_id = null`) or sub-scope level (`scope_id != null`), `[RequirePermission("module.action")]` authorization policies, anti-privilege-escalation checks, and last-owner protection.
   - **`AuditLogs`:** Immutable append-only `audit_logs` table (partitioned), automatic audit recording via Wolverine outbox/behaviors for auth, org, scope, membership, invitation, and RBAC mutations, plus tenant-scoped query API.

3. **Database Migrations & RLS:**
   - Generate EF Core migrations + idempotent SQL migration applying `FORCE ROW LEVEL SECURITY` and policies across all tenant-scoped and user-bridge tables.
   - Verify application runtime uses `saas_app_user` (never table owner).

---

## 2. Frontend Implementation Tasks (Next.js 16 + React 19 + TypeScript)

1. **Typed API Client & Auth Session Layer:**
   - Generate TypeScript types from ASP.NET Core OpenAPI (`openapi-typescript`) and configure `openapi-fetch` client with automatic cookie/token refresh and RFC 9457 error parsing.
2. **Tenant Store & In-Flight Isolation (`nextjs-tenant-switching` skill):**
   - Implement Zustand `useTenantStore` (`activeOrgId`, `activeScopeId`, `organizations`, `permissions`).
   - Implement `useTenantQuery` and `useTenantMutation` hooks that stamp `requestOrgId` at invocation time and discard stale responses if `requestOrgId !== activeOrgId`.
3. **UI Screens (`frontend/src/app/`):**
   - `(auth)/`: Login, Signup, Verify Email, Forgot/Reset Password, MFA Challenge.
   - `(dashboard)/`: App Shell (Responsive Sidebar, Topbar, Organization Switcher, Sub-Scope Selector, Profile Menu, Theme Toggle), Onboarding/Create First Organization screen, Dashboard overview, Members & Invitations management, Roles & Permissions matrix editor, Sub-Scopes tree/list management, Organization Settings, User Profile & Security (Sessions/MFA), and Audit Logs viewer.
   - Enforce permission-based UI visibility (`<Can permission="roles.manage">`) while keeping backend authorization authoritative.

---

## 3. Mandatory Automated Test Suites

1. **Architecture Tests (`SaaS.ArchitectureTests`):**
   - Verify modules do not reference internal types of other modules (`Domain`/`Infrastructure`), and all tenant entities implement `ITenantEntity`.
2. **Integration & Security Tests (`SaaS.IntegrationTests` with Testcontainers PostgreSQL):**
   - **Cross-Tenant Isolation (as `saas_app_user`):**
     - Cross-tenant read, write, update, delete, list, and audit-log export attempts return 0 rows / 403/404.
     - Unset `app.current_tenant_id` fails closed (returns 0 rows).
   - **Lifecycle & Security Edge Cases:**
     - Removed member immediately loses access on next request.
     - Suspended organization blocks restricted mutations.
     - Role revocation takes effect immediately on subsequent requests.
     - Invitation replay (accepting twice, expired token, wrong email) is rejected.
     - Refresh token reuse revokes entire session family.
     - Last-owner removal/demotion is blocked; privilege escalation is blocked.
3. **Frontend & E2E Tests (Vitest + Playwright):**
   - Full end-to-end flow: `Signup → Login → Create Org → Invite Member → Accept Invite → Switch Org → Verify RBAC Enforcement → View Audit Logs`.
   - **In-Flight Tenant Switch Race Test:** Start slow API request for Org A → switch to Org B → complete Org B request → complete Org A request afterward (with cancellation disabled) → verify Org B UI and TanStack Query cache remain completely uncorrupted by Org A's response.

---

## 4. Release 1 Completion Gate & Report

Run all build, lint, Docker, and test commands:
1. `dotnet build backend/`
2. `dotnet test backend/`
3. `pnpm --dir frontend build && pnpm --dir frontend test`
4. `docker compose -f infra/docker-compose.yml up -d --build` + `/health/ready` verification
5. Playwright E2E suite

Write **`docs/releases/RELEASE_1_REPORT.md`** listing:
- Implemented features & modified files
- Migrations & API endpoints
- Exact test execution outputs (`PASS` / `FAIL` / `OPEN` for every Release 1 Acceptance Criterion)
- Security review checklist & known limitations

**Stop after publishing `docs/releases/RELEASE_1_REPORT.md`.**
