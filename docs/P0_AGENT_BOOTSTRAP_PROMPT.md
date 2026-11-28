# PHASE 0 (P0): Agent Workspace, Rules, Skills & Solution Skeleton Bootstrap

## Role & Objective
Act as a Principal Software Architect and Developer Experience (DX) Lead.
Your sole task in **Phase 0** is to initialize the repository structure and configure the **AI Agent Operating System** (`CLAUDE.md`, `GEMINI.md`, `.cursor/rules/`, `.agents/skills/`, and architectural guardrails) so that Claude Code, Cursor, Gemini / Antigravity, and Codex execute Phases 1–4 with deterministic consistency, strict multi-tenant security, and zero architectural drift.

**Do NOT implement business features in Phase 0.** Only create the workspace configuration, agent instructions, reusable agent skills, and empty solution/workspace skeletons with CI/architecture test wiring.

---

## 1. Repository & Directory Structure to Create

Create the following root layout:

```text
.
├── CLAUDE.md                          # Primary instructions for Claude Code
├── GEMINI.md                          # Primary instructions for Gemini CLI / Antigravity
├── AGENTS.md                          # Universal cross-agent instructions (Codex / OpenCode / Cursor)
├── .cursor/
│   └── rules/
│       ├── 00-global-architecture.mdc
│       ├── 10-dotnet-backend-rls.mdc
│       ├── 20-nextjs-tenant-isolation.mdc
│       └── 30-testing-and-gates.mdc
├── .agents/
│   └── skills/
│       ├── postgres-rls-efcore/
│       │   └── SKILL.md
│       ├── modular-monolith-slice/
│       │   └── SKILL.md
│       ├── nextjs-tenant-switching/
│       │   └── SKILL.md
│       ├── idempotent-billing-webhooks/
│       │   └── SKILL.md
│       └── ssrf-safe-connectors/
│           └── SKILL.md
├── docs/
│   ├── MASTER_REFERENCE_SPEC.md       # Copy of v1.1 Master Reference Spec
│   ├── adrs/                          # Architecture Decision Records directory
│   └── releases/                      # Release verification reports directory
├── backend/                           # .NET 10 Modular Monolith skeleton
├── frontend/                          # Next.js 16 App Router skeleton
└── infra/                             # Docker Compose & PostgreSQL init scripts
```

*(Note: Also symlink or mirror `.agents/skills/` to `.claude/skills/` if needed so both Claude Code and `.agents`-compatible tools discover every skill natively.)*

---

## 2. Exact Specifications for Agent Instruction Files

### A. `AGENTS.md`, `CLAUDE.md`, and `GEMINI.md`
Keep `AGENTS.md` as the canonical shared rulebook, and make `CLAUDE.md` and `GEMINI.md` concise, tool-specific entrypoints that reference `@AGENTS.md`, `@docs/MASTER_REFERENCE_SPEC.md`, and the `.agents/skills/` catalog.
Include:
1. **Tech Stack Contract:** .NET 10.0.15+ (C# 14, EF Core 10, WolverineFX, OpenIddict, Scalar), Next.js 16.4.5+ (React 19.3, TypeScript strict, Tailwind v4, shadcn/ui, TanStack Query v5, Zustand v5, `openapi-fetch`), PostgreSQL 18+, Valkey/Redis, MinIO.
2. **Non-Negotiable Invariants:**
   - Never trust `tenant_id` from client payloads/headers without verifying `organization_memberships`.
   - Every tenant-scoped DB query runs inside a transaction with `SET LOCAL app.current_tenant_id`.
   - Application runtime connects as non-superuser `saas_app_user` (subject to `FORCE ROW LEVEL SECURITY`).
   - All domain side-effects (emails, webhooks, audit logs) use Wolverine's PostgreSQL Transactional Outbox.
   - Frontend TanStack Query keys must include `organizationId`, and async callbacks must verify `requestOrgId === activeOrgId` before updating state.
   - Feature flags, RBAC permissions (`module.action`), and plan quotas are strictly independent.
3. **Build, Lint & Test Commands:** Exact CLI commands (`dotnet build`, `dotnet test`, `pnpm --dir frontend build`, `pnpm --dir frontend test`, `docker compose config`).
4. **Release Gate Protocol:** Never mark a release complete without executing all automated tests (including Testcontainers RLS isolation tests and NetArchTest boundary rules) and writing a verification report in `docs/releases/`.

### B. `.cursor/rules/*.mdc`
Create focused, glob-scoped rules:
- `00-global-architecture.mdc` (`alwaysApply: true`): Release discipline, no unverified claims, modular boundaries.
- `10-dotnet-backend-rls.mdc` (`globs: backend/**/*.cs`): EF Core transaction + `SET LOCAL`, RFC 9457 ProblemDetails, FluentValidation, no cross-module internal references.
- `20-nextjs-tenant-isolation.mdc` (`globs: frontend/**/*.{ts,tsx}`): TanStack Query tenant keys, in-flight `requestOrgId` check, `openapi-fetch` typed client usage, no raw `fetch` with hardcoded URLs.
- `30-testing-and-gates.mdc` (`globs: **/*Tests*/**`): Testcontainers PostgreSQL requirement for RLS tests, NetArchTest rules, Playwright E2E tenant-switch checks.

### C. `.agents/skills/*/SKILL.md`
Write actionable, step-by-step SOPs with code patterns for each of the 5 skills:
1. **`postgres-rls-efcore`**: How to classify tables (Global vs. User-Bridge vs. Strict Tenant), write `FORCE ROW LEVEL SECURITY` SQL in EF Core migrations, configure `TenantSessionInterceptor` using `SET LOCAL app.current_tenant_id`, and write fail-closed cross-tenant Testcontainers tests.
2. **`modular-monolith-slice`**: How to scaffold a new backend module (`Modules/<Name>/Domain`, `Application`, `Infrastructure`, `Endpoints`, `Contracts`) with Wolverine handlers, FluentValidation, and `NetArchTest` isolation rules.
3. **`nextjs-tenant-switching`**: How to implement `useTenantQuery` / `useTenantMutation` wrappers that bind `requestOrgId` at call time, cancel old queries on org switch, and drop stale responses if `requestOrgId !== activeOrgId`.
4. **`idempotent-billing-webhooks`**: How to implement Stripe/Razorpay webhook handlers with `(provider, provider_event_id)` deduplication, row-level locking (`FOR UPDATE`), and `provider_event_created_at` / `subscription_version` ordering guards.
5. **`ssrf-safe-connectors`**: How to implement outbound HTTP/webhook clients in .NET 10 using a custom `SocketsHttpHandler.ConnectCallback` that resolves DNS and blocks loopback, private, link-local, and cloud metadata IPs (`169.254.169.254`), with `AllowAutoRedirect = false`.

---

## 3. Initial Skeleton Scaffolding (No Business Logic Yet)

1. **Backend (`backend/`):**
   - Create `SaaS.slnx` (or `.sln`) with:
     - `src/SaaS.Api` (.NET 10 Web API + Scalar OpenAPI + Serilog + OpenTelemetry + `/health/live` & `/health/ready`)
     - `src/SaaS.SharedKernel` (`ITenantContext`, `Result<T>`, `DomainEvent`, `PermissionCatalog` base, `HasTenantId` / `HasOptionalScopeId` interfaces)
     - `tests/SaaS.ArchitectureTests` (`NetArchTest.Rules` verifying module isolation)
     - `tests/SaaS.IntegrationTests` (`Testcontainers.PostgreSql` base fixture)
2. **Frontend (`frontend/`):**
   - Initialize Next.js 16 App Router + TypeScript strict + Tailwind CSS v4 + `shadcn/ui` base setup + TanStack Query v5 + Zustand v5 + `openapi-typescript` script in `package.json`.
3. **Infrastructure (`infra/`):**
   - Create `docker-compose.yml` with PostgreSQL 18 (configured with `init.sql` creating `saas_migrator` owner role and `saas_app_user` restricted role), Valkey 8, MinIO, and Mailpit (local email testing).
   - Create `.github/workflows/ci.yml` running backend build, architecture tests, frontend typecheck/lint/build.

---

## 4. Phase 0 Completion Verification

Before finishing Phase 0, execute and verify:
1. `docker compose -f infra/docker-compose.yml config` validates cleanly.
2. `dotnet build backend/` succeeds with 0 warnings/errors.
3. `dotnet test backend/tests/SaaS.ArchitectureTests` runs and passes.
4. `pnpm --dir frontend build` (or `npm run build`) succeeds with 0 TypeScript errors.
5. Verify all agent files (`AGENTS.md`, `CLAUDE.md`, `GEMINI.md`, `.cursor/rules/*.mdc`, `.agents/skills/*/SKILL.md`) exist and are internally consistent.

Output a concise summary of created files and verification results, then stop.
