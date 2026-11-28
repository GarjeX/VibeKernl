# Enterprise Multi-Tenant SaaS Platform — Master Reference Specification (v1.1)

**Architecture:** Modular Monolith (Vertical Slices + NetArchTest Boundaries)  
**Default Stack:** Next.js 16.4.5+ (React 19.3, TypeScript) + ASP.NET Core 10.0.15+ (C# 14) + PostgreSQL 18+ + Valkey/Redis + S3/MinIO  
**Domain Extensibility:** Designed as a reusable multi-product foundation (supports Building Management, Tally Dashboard, Store Price Lists, Jira-style Workspaces, and Attendance Systems).

---

## 1. Governing Execution Rules (Supreme Precedence)

1. **Phase-Gated Execution:** Implement **only** the active phase/release. Never scaffold future-release tables, UI screens, or endpoints unless explicitly authorized in the active phase prompt.
2. **Zero Unverified Claims:** Never claim completion based on code generation alone. Every acceptance criterion must be executed against real builds, Testcontainers PostgreSQL instances, or Playwright browsers and marked `PASS`, `FAIL`, or `OPEN`.
3. **Single Source of Truth:** Avoid duplicating business rules across layers. Permission keys live in a static C# `PermissionCatalog` synced to PostgreSQL; API contracts are generated from ASP.NET Core OpenAPI into TypeScript via `openapi-typescript`.
4. **No Placeholder APIs:** Every delivered screen in a release must connect to real, persisted, authorized backend endpoints.

---

## 2. Technology Stack & Pinning

### Frontend (`frontend/`)
- **Framework:** Next.js 16.4.5+ (App Router, Turbopack, Standalone Docker output) & React 19.3+
- **Language:** TypeScript 5.8+ (`strict: true`)
- **Styling & UI:** Tailwind CSS v4, `shadcn/ui` (Radix UI), Lucide React, `next-themes`
- **State & Data:** TanStack Query v5, Zustand v5, `openapi-fetch` + `openapi-typescript`
- **Forms, Tables & Charts:** React Hook Form, Zod, `@hookform/resolvers`, TanStack Table v8, Recharts
- **Testing:** Vitest, Testing Library, Playwright

### Backend (`backend/`)
- **Runtime:** .NET 10.0.15+ (LTS) / ASP.NET Core 10 Minimal APIs or Controllers + C# 14
- **ORM & Data:** Entity Framework Core 10 + `Npgsql.EntityFrameworkCore.PostgreSQL` (plus Dapper for heavy read-only analytics)
- **Messaging, Outbox & Jobs:** WolverineFX (PostgreSQL durable outbox & background execution; zero commercial license)
- **Auth & SSO:** ASP.NET Core Identity + OpenIddict v6+ (OAuth2/OIDC, PKCE, Refresh Token Rotation) + Google/Microsoft OAuth
- **Caching & Resilience:** `Microsoft.Extensions.Caching.Hybrid` (`HybridCache` L1 memory + L2 Valkey/Redis), `Microsoft.Extensions.Http.Resilience` (Polly v8), `System.Threading.RateLimiting`
- **API & Testing:** `Microsoft.AspNetCore.OpenApi` + `Scalar.AspNetCore`, FluentValidation, Serilog + OpenTelemetry, xUnit v3, Shouldly, `NetArchTest.Rules`, `Testcontainers.PostgreSql`

### Infrastructure (`infra/`)
- Docker & Docker Compose (local & small single-VPS production)
- PostgreSQL 18+ (with `UUIDv7` keys, `JSONB`, Row-Level Security, declarative monthly partitioning for event tables)
- Valkey 8 / Redis 7+ (distributed cache, SignalR backplane, rate-limiting)
- MinIO (local S3) / AWS S3 / Cloudflare R2 (production object storage)

---

## 3. Multi-Tenant & Sub-Scope Architecture

### 3.1 Tenancy & Hierarchical Sub-Scopes
- **Shared Database + `tenant_id` Isolation** as default.
- **Hierarchical Sub-Scopes (`tenant_scopes`):** Optional self-referencing hierarchy (`id`, `tenant_id`, `parent_scope_id`, `scope_type`, `name`, `code`) allowing a single organization to partition resources and RBAC into sub-units (e.g., *Projects* in Jira, *Towers/Units* in BMS, *Branches/Departments* in Attendance, *Tally Companies* in Tally Dashboard).
- **Multi-Org & Multi-Scope Membership:** One `user` can belong to multiple `organizations`, and hold roles either at the **Organization level** (`scope_id IS NULL`) or bound to a specific **Sub-Scope** (`scope_id = <uuid>`).

### 3.2 Tenant Resolution Pipeline (Every Request)
1. Authenticate actor (JWT / HttpOnly session cookie / API Key).
2. Resolve target `organizationId` (from route `/api/v1/organizations/{organizationId}/...` or validated host/slug). **Never trust `X-Tenant-Id` headers blindly without membership verification.**
3. Validate `user.status == Active`.
4. Validate `organization.status == Active` (block mutating/restricted ops if `Suspended`).
5. Validate active `organization_membership` for `(userId, organizationId)`.
6. Compute effective permissions for `(membership, optional scopeId)`.
7. Bind `ITenantContext` (scoped service) and open DB transaction with `SET LOCAL app.current_tenant_id = '<uuid>'`.

### 3.3 PostgreSQL Row-Level Security (RLS) Rules
Classify all tables into three explicit tiers:
1. **Global Platform Tables (`NO RLS`):** `users`, `plans`, `permissions`, `integration_providers`, `platform_admins`, `platform_settings`.
2. **User-Bridge Tables (`DUAL POLICY`):** `organization_memberships` — policy allows access when `user_id = current_setting('app.current_user_id', true)::uuid` OR `tenant_id = current_setting('app.current_tenant_id', true)::uuid`. (Required so users can list their orgs at login before selecting a tenant.)
3. **Strict Tenant-Scoped Tables (`FORCE ROW LEVEL SECURITY`):** `tenant_scopes`, `invitations`, `roles`, `membership_roles`, `subscriptions`, `usage_records`, `feature_flag_rules`, `integration_connections`, `audit_logs`, `notifications`, `api_keys`, `webhooks`, `files`, `tenant_sequences`.
   - Policy: `tenant_id = NULLIF(current_setting('app.current_tenant_id', true), '')::uuid` (or `current_setting('app.bypass_rls', true) = 'true'` strictly for verified platform-admin / background system transactions).
   - **Fail-Closed Default:** If `app.current_tenant_id` is unset or empty, queries MUST return **0 rows** and reject inserts/updates.
   - Connect application runtime using a **non-superuser, non-table-owner** PostgreSQL role (`saas_app_user`); reserve owner/migration role (`saas_migrator`) exclusively for EF Core migrations.

---

## 4. Identity, RBAC & Security Standards

- **Single Identity Owner:** ASP.NET Core Identity + OpenIddict owns credentials, MFA (TOTP + backup codes), session records, and refresh token rotation. Do not introduce a second identity database.
- **Token Security:** Short-lived JWT access tokens (5–15 min) + rotating refresh tokens stored in `HttpOnly`, `Secure`, `SameSite=Lax/Strict` cookies (with CSRF protection on cookie-authenticated endpoints).
- **RBAC (`module.action`):**
  - System roles: `PlatformSuperAdmin`, `PlatformSupportAdmin` (Global); `OrganizationOwner`, `OrganizationAdmin`, `Manager`, `Member`, `Viewer` (Tenant).
  - Custom roles compose permissions strictly from the code-defined `PermissionCatalog`.
  - **Anti-Escalation:** An actor cannot grant a role or permission they do not themselves possess; `OrganizationOwner` cannot have its last owner removed or demoted without explicit ownership transfer.
- **SSRF Protection (Webhooks & Outbound Integrations):**
  - Validate URLs (HTTPS required in production) **and** enforce IP blocking at the socket level (`SocketsHttpHandler.ConnectCallback`) rejecting loopback (`127.0.0.0/8`, `::1`), RFC1918 private (`10/8`, `172.16/12`, `192.168/16`), link-local/cloud metadata (`169.254.169.254`, `fe80::/10`), and multicast ranges. Disable automatic HTTP redirects.
- **Transactional Outbox:** All domain events that trigger emails, webhooks, audit entries, or background syncs must be persisted in the same PostgreSQL transaction via Wolverine's outbox before dispatch.

---

## 5. Frontend Multi-Tenant State & In-Flight Isolation

1. **Tenant-Keyed Cache:** Every tenant-scoped TanStack Query key MUST start with `['orgs', organizationId, ...]` (and include `scopeId` when scoped).
2. **Organization Switching Protocol:**
   - Update active `organizationId` in Zustand store & URL.
   - Cancel active queries for the previous `organizationId` (`queryClient.cancelQueries`).
   - Remove/invalidate stale tenant cache entries and reset local form/modal state.
   - Fetch new tenant context and re-evaluate UI permissions.
3. **In-Flight Response Isolation (Mandatory):**
   - Every async fetch/mutation captures `requestOrgId` at invocation time.
   - Before committing response data, error states, or toasts to active UI state, verify `requestOrgId === useTenantStore.getState().activeOrgId`. Discard stale responses silently if the user switched orgs mid-flight.

---

## 6. Billing, Quotas & Feature Flag Independence

- **Strict Separation:**
  1. Authenticate actor → 2. Verify active membership → 3. Check RBAC `module.action` permission → 4. Check Subscription Plan Entitlement & Quota → 5. Evaluate Feature Flag.
  - **Rule:** A Feature Flag NEVER grants an RBAC permission or bypasses a plan quota.
- **Order-Safe Billing Webhooks (Stripe & Razorpay):**
  - Deduplicate via unique `(provider, provider_event_id)` constraint.
  - Guard state transitions using `provider_event_created_at` and/or `subscription_version` inside a serializable/row-locked transaction (`SELECT ... FOR UPDATE`). Older delayed webhooks MUST be logged as `IgnoredStale` and never overwrite newer subscription states.
- **Atomic Quotas:** Enforce quota increments (`users`, `projects`, `storage_bytes`, `api_requests`) atomically in PostgreSQL (`UPDATE usage_counters SET used = used + @delta WHERE tenant_id = @tid AND used + @delta <= limit`) to prevent race-condition overshoots.
