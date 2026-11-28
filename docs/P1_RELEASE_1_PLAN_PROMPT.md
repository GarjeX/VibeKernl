# PHASE 1 (P1): Release 1 Architecture, Schema & Contract Design (Plan Gate)

## Role & Objective
Act as a Principal Software Architect, Database Architect, and Application Security Engineer.
Read `@AGENTS.md`, `@docs/MASTER_REFERENCE_SPEC.md`, and the `.agents/skills/` directory.

Your objective in **Phase 1** is to inspect the Phase 0 workspace and produce the **complete, binding technical design for Release 1 (Tenant Foundation)**—without writing feature implementation code yet.

**Release 1 Scope:**
- Identity & Auth (Signup, Login, Logout, Email Verification, Password Reset, Refresh Token Rotation via HttpOnly Cookies, TOTP MFA + Backup Codes, Login Attempt Tracking & Lockout).
- User Profiles & Account Lifecycle (Active, Suspended, PendingDeletion).
- Organizations & Hierarchical Sub-Scopes (`tenant_scopes` supporting optional sub-units like Projects/Branches/Towers/Companies).
- Multi-Org Membership & Organization Switching (including frontend in-flight response isolation).
- Single-Use Expiring Organization Invitations (with replay protection).
- Fixed + Custom-Composable RBAC (`module.action` catalog, organization-level and sub-scope-level role assignments, anti-escalation, last-owner protection).
- PostgreSQL Row-Level Security (`FORCE ROW LEVEL SECURITY` with `saas_app_user` + `SET LOCAL app.current_tenant_id`).
- Tenant-Scoped Gapless Sequence Generator (`tenant_sequences`) & Transactional Audit Logs (`audit_logs` partitioned).
- Minimal Platform Controls (CLI/internal seed & endpoint for org suspension/reactivation).

---

## Mandatory Deliverables to Produce in `docs/release-1/`

Create the following markdown design documents in `docs/release-1/`:

1. **`01-architecture-decisions.md` (ADRs):**
   - ADR-001: Identity Ownership (ASP.NET Core Identity + OpenIddict vs. external IdP) & Cookie/JWT token flow with Next.js App Router.
   - ADR-002: Modular Monolith Vertical Slice structure & cross-module communication via `Contracts` + Wolverine Transactional Outbox.
   - ADR-003: PostgreSQL RLS Strategy (Global vs. User-Bridge vs. Strict Tenant tables, `SET LOCAL` transaction interceptor, bypass policy for system jobs).
   - ADR-004: Hierarchical Sub-Scopes (`tenant_scopes`) & scoped RBAC evaluation algorithm.
   - ADR-005: Frontend Tenant-Switching & In-Flight Request Isolation architecture.

2. **`02-database-erd-and-rls.md`:**
   - Complete normalized PostgreSQL 18 schema (UUIDv7 PKs, FKs, unique partial indexes `WHERE deleted_at IS NULL`, `created_at`, `updated_at`) for Release 1 tables:
     - Identity: `users`, `user_profiles`, `user_sessions`, `refresh_tokens`, `verification_tokens`, `two_factor_secrets`, `login_attempts`
     - Tenancy: `organizations`, `tenant_scopes`, `organization_memberships`, `invitations`, `tenant_sequences`
     - RBAC: `roles`, `permissions`, `role_permissions`, `membership_roles`
     - Audit & Outbox: `audit_logs` (monthly partitioned), `wolverine_outgoing_envelopes` / `outbox`
   - Explicit RLS policy SQL statements for every single table, categorized by tier.

3. **`03-rbac-permission-matrix.md`:**
   - Complete `PermissionCatalog` (`module.action` keys) for Release 1.
   - Default permission matrix across `PlatformSuperAdmin`, `PlatformSupportAdmin`, `OrganizationOwner`, `OrganizationAdmin`, `Manager`, `Member`, and `Viewer`.
   - Exact policy rules for role delegation, ownership transfer, last-owner protection, and sub-scope inheritance.

4. **`04-api-contracts.md`:**
   - Versioned REST endpoints (`/api/v1/auth/...`, `/api/v1/users/me/...`, `/api/v1/organizations/...`, `/api/v1/organizations/{organizationId}/scopes/...`, `/api/v1/organizations/{organizationId}/members/...`, `/api/v1/organizations/{organizationId}/roles/...`, `/api/v1/organizations/{organizationId}/invitations/...`, `/api/v1/organizations/{organizationId}/audit-logs/...`, `/api/v1/platform/organizations/{organizationId}/status`).
   - Request/Response DTO schemas, pagination/filtering query parameters, and RFC 9457 ProblemDetails error codes.

5. **`05-ui-screens-and-state-flow.md`:**
   - Release 1 Next.js App Router route groups (`(public)`, `(auth)`, `(dashboard)`), screen list, permission guards, and exact Zustand + TanStack Query org-switching flow diagram.

6. **`06-task-breakdown-and-test-plan.md`:**
   - Ordered implementation checklist for Phase 2 and the exact Acceptance Test Matrix (including mandatory cross-tenant RLS tests, invitation replay tests, and disabled-cancellation in-flight response tests).

---

## Stopping Gate
Review all 6 documents for internal consistency (every API DTO matches the DB schema, every permission key matches `PermissionCatalog`, every tenant table has an RLS policy).
Present an executive summary of the design decisions and **STOP** for human review before running `P2_RELEASE_1_BUILD_PROMPT.md`.
