# Release 1 Architecture Decision Records (ADRs)

**Status:** Proposed for Release 1 Gate  
**Scope:** Tenant Foundation (Identity, Orgs, Sub-Scopes, RBAC, RLS, Invitations, Audit Logs)  
**References:** `@AGENTS.md`, `@docs/MASTER_REFERENCE_SPEC.md`

---

## ADR-001: Identity Ownership & Cookie/JWT Token Flow with Next.js App Router

### Context
Release 1 requires local email/password authentication, email verification, password reset, TOTP MFA with backup codes, session management, and refresh token rotation—while keeping Next.js 16 App Router (Server + Client Components) secure against XSS and CSRF.

### Decision
1. **Single Identity Owner:** ASP.NET Core Identity + OpenIddict v6+ owns all user credentials, MFA secrets, session records, and token issuance in PostgreSQL. No external IdP database is introduced.
2. **Dual-Token Flow:**
   - **Access Token (JWT):** Short-lived (10 minutes), signed by OpenIddict, returned in the JSON response body and held in memory on the frontend (never in `localStorage` or `sessionStorage`).
   - **Refresh Token (Opaque Rotating Token):** Long-lived (14 days sliding / 30 days absolute), stored as an `HttpOnly`, `Secure`, `SameSite=Lax` cookie scoped to `/api/v1/auth` (`Path=/api/v1/auth`).
3. **Reuse Detection (Token Family Revocation):**
   - Each login creates a `token_family_id`. Every `/api/v1/auth/refresh` call rotates the refresh token (`replaced_by_token_id` + `revoked_at`).
   - If a previously rotated/revoked refresh token is presented again, the backend immediately revokes the **entire** `token_family_id` and its associated `user_sessions` row, returning `401 Unauthorized` (`auth.token_reuse_detected`).
4. **CSRF Protection:** Cookie-authenticated endpoints (`/api/v1/auth/refresh`, `/api/v1/auth/logout`) require a custom `X-CSRF-Protection: 1` header (enforced by ASP.NET Core middleware) in addition to `SameSite=Lax` and strict CORS origin allowlisting.

### Consequences
- Access tokens cannot be stolen via `localStorage` XSS.
- Refresh token replay is detected and neutralized immediately.
- Next.js Server Components that need initial auth state call `/api/v1/auth/refresh` or forward cookies via a BFF/server helper, while client `openapi-fetch` middleware transparently refreshes expired access tokens.

---

## ADR-002: Modular Monolith Vertical Slice Structure & Transactional Outbox

### Context
The platform must support multiple product domains without spaghetti cross-module coupling, and all side-effects (invitation emails, audit logs) must be atomic with database writes.

### Decision
1. **Module Layout (`backend/src/Modules/<ModuleName>/`):**
   Release 1 defines six modules:
   - `Auth` (Signup, Login, Logout, Refresh, Verification, Password Reset, TOTP MFA, Lockout)
   - `Users` (Profile CRUD, Password Change, Active Sessions, Account Lifecycle)
   - `Organizations` (Org CRUD, Suspension/Reactivation, `Scopes` / `tenant_scopes`, `tenant_sequences`)
   - `Memberships` (Org Memberships, Single-Use Expiring `Invitations`)
   - `RBAC` (`PermissionCatalog`, System & Custom Roles, Role Assignments, `[RequirePermission]` enforcement)
   - `AuditLogs` (Partitioned immutable `audit_logs` + query API)
2. **Internal Layering:** Each module contains `Contracts/`, `Domain/`, `Application/`, `Infrastructure/`, and `Endpoints/`.
3. **Boundary Enforcement (`SaaS.ArchitectureTests`):**
   - Modules may ONLY reference another module's `Contracts` assembly/namespace and `SaaS.SharedKernel`.
   - `Domain` may NOT reference `Infrastructure`, `Endpoints`, EF Core, or ASP.NET Core.
4. **Transactional Outbox (WolverineFX):**
   - Domain handlers persist entity state and publish integration events (`InvitationCreatedIntegrationEvent`, `AuditLogEntryIntegrationEvent`, `EmailVerificationRequestedIntegrationEvent`) in the **same PostgreSQL transaction** via Wolverine's durable outbox (`wolverine_outgoing_envelopes`).

### Consequences
- Zero lost emails or missing audit logs on process crashes.
- Clean extraction path if any module is later moved to an independent service.

---

## ADR-003: PostgreSQL 18 Row-Level Security (RLS) Strategy

### Context
Multi-tenant isolation must be enforced at the database engine layer so a missing `.Where(x => x.TenantId == ...)` in EF Core or Dapper cannot leak cross-tenant data.

### Decision
1. **Three-Tier Table Classification:**
   - **Global Platform Tables (`NO RLS`):** `users`, `user_profiles`, `user_sessions`, `refresh_tokens`, `verification_tokens`, `two_factor_secrets`, `login_attempts`, `permissions`, `wolverine_*`.
   - **User-Bridge Tables (`DUAL POLICY`):** `organization_memberships` — `USING` allows access when `user_id = NULLIF(current_setting('app.current_user_id', true), '')::uuid` OR `tenant_id = NULLIF(current_setting('app.current_tenant_id', true), '')::uuid`.
   - **Strict Tenant-Scoped Tables (`FORCE ROW LEVEL SECURITY`):** `organizations` (scoped by `id = current_tenant_id` for tenant reads, or `bypass_rls` for creation/platform ops), `tenant_scopes`, `invitations`, `roles`, `role_permissions`, `membership_roles`, `tenant_sequences`, `audit_logs`.
2. **Role Separation:**
   - `saas_migrator` (table owner) runs EF Core migrations exclusively.
   - `saas_app_user` (non-superuser, `NOBYPASSRLS`, `NOINHERIT`) is used by `SaaS.Api` at runtime, ensuring `FORCE ROW LEVEL SECURITY` always applies.
3. **Transaction-Scoped Binding (`TenantTransactionInterceptor`):**
   - Every tenant-scoped request runs the 7-step Tenant Resolution Pipeline in middleware/endpoint filter, binds `ITenantContext`, and opens a PostgreSQL transaction where `TenantTransactionInterceptor` executes:
     ```sql
     SELECT set_config('app.current_user_id', @uid, true),
            set_config('app.current_tenant_id', @tid, true);
     ```
   - `is_local = true` (`SET LOCAL`) guarantees settings reset automatically on `COMMIT`/`ROLLBACK` and never leak across pooled Npgsql connections.
4. **Fail-Closed Default:** Unset or empty `app.current_tenant_id` evaluates `NULLIF(..., '')::uuid` to `NULL`, returning 0 rows and rejecting writes.
5. **System Bypass (`app.bypass_rls`):** Reserved strictly for verified platform-admin endpoints, signup/login flows, and background outbox workers inside explicit `BypassRls` scopes.

---

## ADR-004: Hierarchical Sub-Scopes (`tenant_scopes`) & Scoped RBAC Evaluation

### Context
Different products built on this kernel require sub-tenant partitioning (e.g., Projects, Branches, Towers, Tally Companies) with both org-wide roles and sub-scope-specific roles.

### Decision
1. **Hierarchy Representation:** `tenant_scopes` stores `id`, `tenant_id`, `parent_scope_id` (nullable FK), `scope_type`, `name`, `code`, and a materialized `path` (e.g., `/root-id/child-id/`) + `depth` (`int`).
2. **Role Assignment Scope:** `membership_roles` has a nullable `scope_id`:
   - `scope_id IS NULL`: Organization-level role (applies across the entire org and all sub-scopes).
   - `scope_id = <uuid>`: Sub-scope-level role (applies to `scope_id` and its descendants).
3. **Effective Permission Algorithm:**
   For `(membershipId, targetScopeId)`:
   - Collect all `role_permissions` for `membership_roles` where `scope_id IS NULL`.
   - If `targetScopeId` is provided, also collect `role_permissions` where `scope_id` is `targetScopeId` or any ancestor of `targetScopeId` (via `path` prefix match).
   - Effective permissions = **union** of collected permission keys.
4. **Anti-Escalation & Last-Owner Protection:**
   - An actor cannot create/edit a role with permissions they do not possess, nor assign a role containing permissions they do not possess.
   - Removing or demoting the last `OrganizationOwner` membership (`scope_id IS NULL`) is rejected with `409 Conflict` (`rbac.last_owner_protected`) unless ownership is explicitly transferred first.

---

## ADR-005: Frontend Tenant-Switching & In-Flight Request Isolation

### Context
If a user switches from Organization A to Organization B while a slow API call for Organization A is still in flight, Organization A's late response must never overwrite Organization B's UI or TanStack Query cache.

### Decision
1. **Tenant-Keyed Cache:** Every tenant-scoped TanStack Query key MUST start with `['orgs', organizationId, ...]` (and `['orgs', organizationId, 'scopes', scopeId, ...]` when sub-scoped).
2. **Organization Switching Protocol:**
   1. Capture `previousOrgId` from `useTenantStore`.
   2. Set `activeOrgId = nextOrgId` (and `activeScopeId = null`) in Zustand and navigate to `/orgs/[nextOrgId]/...`.
   3. Call `queryClient.cancelQueries({ queryKey: ['orgs', previousOrgId] })`.
   4. Call `queryClient.removeQueries({ queryKey: ['orgs', previousOrgId] })`.
   5. Reset transient modal/drawer/form state.
3. **In-Flight Response Isolation (Defense in Depth):**
   - `useTenantQuery` and `useTenantMutation` capture `const requestOrgId = activeOrgId` at invocation time.
   - Before returning data or committing `onSuccess`/`onError` state/toasts, they check `requestOrgId === useTenantStore.getState().activeOrgId`.
   - Even if request cancellation is disabled or a response races, stale responses are silently discarded (`AbortError` / no-op) and never touch active UI state.
