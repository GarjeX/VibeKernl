# AGENTS.md — Canonical Engineering & Architecture Rulebook

This file is the single source of truth for all AI coding agents (Claude Code, Gemini / Antigravity, Cursor, Codex, OpenCode) operating in this repository.
Always consult `@docs/MASTER_REFERENCE_SPEC.md` for full architectural specifications.

---

## 1. Tech Stack Contract

- **Backend (`backend/`):** .NET 10.0.15+ (LTS), C# 14, ASP.NET Core 10 Minimal APIs / Controllers, Entity Framework Core 10 + `Npgsql.EntityFrameworkCore.PostgreSQL`, WolverineFX (PostgreSQL durable outbox & messaging), ASP.NET Core Identity + OpenIddict v6+, `Microsoft.AspNetCore.OpenApi` + `Scalar.AspNetCore`, FluentValidation, Serilog + OpenTelemetry, `HybridCache` (L1 memory + L2 Valkey/Redis), `NetArchTest.Rules`, `Testcontainers.PostgreSql`, xUnit v3, Shouldly.
- **Frontend (`frontend/`):** Next.js 16.4.5+ (App Router, Turbopack, `output: 'standalone'`), React 19.3+, TypeScript 5.8+ (`strict: true`), Tailwind CSS v4, `shadcn/ui` (Radix UI), Lucide React, `next-themes`, TanStack Query v5, Zustand v5, `openapi-fetch` + `openapi-typescript`, React Hook Form + Zod, TanStack Table v8, Recharts, Vitest, Testing Library, Playwright.
- **Infrastructure (`infra/`):** PostgreSQL 18+ (`UUIDv7`, `JSONB`, Row-Level Security), Valkey 8 / Redis, MinIO (local S3), Mailpit (local SMTP), Docker Compose.

---

## 2. Non-Negotiable Invariants

1. **Zero Unverified Claims:** Never claim completion based on code generation alone. Execute real builds, Testcontainers PostgreSQL tests, NetArchTest checks, and Playwright tests, and report exact results (`PASS`, `FAIL`, `OPEN`).
2. **Phase-Gated Execution:** Implement **only** the active phase/release. Do not scaffold future-release tables, endpoints, or UI screens unless explicitly authorized.
3. **Never Trust Client Tenant Headers:** Never trust `tenant_id` or `X-Tenant-Id` from client payloads or headers without verifying active `organization_memberships` for `(userId, organizationId)`.
4. **PostgreSQL Row-Level Security (RLS):**
   - Every tenant-scoped DB query MUST run inside a transaction with `SET LOCAL app.current_tenant_id = '<uuid>'`.
   - Application runtime MUST connect as non-superuser, non-table-owner `saas_app_user` (subject to `FORCE ROW LEVEL SECURITY`). Reserve `saas_migrator` exclusively for EF Core migrations.
   - Fail-closed default: unset or empty `app.current_tenant_id` returns 0 rows and rejects writes.
5. **Transactional Outbox:** All domain side-effects (emails, webhooks, audit logs, background syncs) MUST use Wolverine's PostgreSQL Transactional Outbox in the same transaction.
6. **Frontend Tenant Isolation:**
   - Every tenant-scoped TanStack Query key MUST start with `['orgs', organizationId, ...]` (plus `scopeId` when scoped).
   - Every async callback/mutation MUST capture `requestOrgId` at invocation time and verify `requestOrgId === useTenantStore.getState().activeOrgId` before updating UI state or showing toasts.
   - Use `openapi-fetch` with generated types from OpenAPI; never use raw `fetch` with hardcoded URLs.
7. **Independence of Auth, RBAC, Quotas, and Feature Flags:**
   - Execution order: Authenticate → Verify Membership → Check RBAC (`module.action`) → Check Plan Entitlement & Atomic Quota → Evaluate Feature Flag.
   - A Feature Flag NEVER grants an RBAC permission or bypasses a plan quota.
8. **Modular Monolith Boundaries:** Modules communicate via `Contracts` / integration events (Wolverine) only—never via direct internal `Domain` or `Infrastructure` references. Enforced by `SaaS.ArchitectureTests`.

---

## 3. Build, Lint & Test Commands

Run from repository root:

```bash
# Infrastructure validation
docker compose -f infra/docker-compose.yml config

# Backend build & tests
dotnet build backend/
dotnet test backend/tests/SaaS.ArchitectureTests
dotnet test backend/tests/SaaS.IntegrationTests

# Frontend typecheck, lint & build
pnpm --dir frontend typecheck
pnpm --dir frontend lint
pnpm --dir frontend build
pnpm --dir frontend test
```

---

## 4. Available Skills (`.agents/skills/`)

Consult the relevant skill SOP before implementing in these domains:
- `postgres-rls-efcore` — Table classification, `FORCE ROW LEVEL SECURITY` migrations, `TenantSessionInterceptor`, Testcontainers isolation tests.
- `modular-monolith-slice` — Scaffolding `Modules/<Name>/{Domain,Application,Infrastructure,Endpoints,Contracts}` with Wolverine, FluentValidation, and NetArchTest rules.
- `nextjs-tenant-switching` — `useTenantQuery` / `useTenantMutation`, query cancellation on org switch, stale in-flight response rejection.
- `idempotent-billing-webhooks` — Stripe/Razorpay deduplication `(provider, provider_event_id)`, `FOR UPDATE` locking, stale-event ordering guards.
- `ssrf-safe-connectors` — Outbound HTTP clients using `SocketsHttpHandler.ConnectCallback` IP filtering and `AllowAutoRedirect = false`.

---

## 5. Release Gate Protocol

Never mark a release or phase complete without:
1. Running all automated builds, linters, NetArchTest boundary rules, and Testcontainers RLS isolation tests (plus Playwright E2E checks when UI exists).
2. Recording actual observed results in a verification report under `docs/releases/`.
