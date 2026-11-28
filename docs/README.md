# Enterprise Multi-Tenant SaaS Foundation — Phase-Wise AI Execution Pack

**Target Stack:** Next.js 16.4.5+ (React 19.3, TypeScript, Tailwind CSS v4, shadcn/ui, TanStack Query v5) + ASP.NET Core 10.0.15+ (C# 14, EF Core 10, WolverineFX, OpenIddict) + PostgreSQL 18+ + Valkey/Redis + MinIO/S3.

**Design Goal:** Reusable multi-tenant kernel capable of powering diverse products (Building Management System, Tally Dashboard, Store Price List, Jira Clone, Attendance System) without rewriting auth, tenant isolation, hierarchical sub-scopes, RBAC, billing, or security infrastructure.

---

## Folder Structure

```text
saas-execution-pack/
├── README.md                          # Execution guide & prompt sequencing rules
├── 00_MASTER_REFERENCE_SPEC.md        # Consolidated v1.1 architecture & security rules
├── P0_AGENT_BOOTSTRAP_PROMPT.md       # Run FIRST: Creates CLAUDE.md, GEMINI.md, .agents/, rules & skills
├── P1_RELEASE_1_PLAN_PROMPT.md        # Run SECOND: Repo assessment, ADRs, ERD, RLS & API contracts (Plan Gate)
├── P2_RELEASE_1_BUILD_PROMPT.md       # Run THIRD: Implements Release 1 (Auth, Orgs, Sub-Scopes, RBAC, RLS, Switching, Audit)
├── P3_RELEASE_2_BILLING_QUOTAS.md     # Run FOURTH: Subscriptions (Stripe/Razorpay), Out-of-order billing, Atomic Quotas, Feature Flags
├── P4_RELEASE_3_INTEGRATIONS_SEC.md   # Run FIFTH: Push/Pull Integrations, Webhooks (SSRF-safe), SignalR Hub, Security Center, Onboarding
└── P5_RELEASE_4_ENTERPRISE_SCALE.md   # Run SIXTH: Super Admin Panel, Support Impersonation, White-Labeling, Public Portals, A/B Rollouts
```

---

## How to Execute with Coding Agents (Claude Code, Cursor, Antigravity, Codex)

1. **Initialize Repository & Agent Rules (`P0_AGENT_BOOTSTRAP_PROMPT.md`):**
   - Place `00_MASTER_REFERENCE_SPEC.md` in `docs/MASTER_REFERENCE_SPEC.md` (or let P0 create it).
   - Run `P0_AGENT_BOOTSTRAP_PROMPT.md` first. It scaffolds `CLAUDE.md`, `GEMINI.md`, `.cursor/rules/`, and `.agents/skills/` (including PostgreSQL RLS, Out-of-Order Billing, SSRF-Safe Webhooks, and TanStack Query Tenant-Switch Isolation skills) so every subsequent phase automatically obeys your architectural guardrails.
2. **Design & Gate Release 1 (`P1_RELEASE_1_PLAN_PROMPT.md`):**
   - Run `P1` in Plan/Architect mode. Review the generated ADRs, PostgreSQL RLS policies, ERD (including `tenant_scopes` for sub-scopes), and OpenAPI contracts before writing feature code.
3. **Build & Verify Release 1 (`P2_RELEASE_1_BUILD_PROMPT.md`):**
   - Run `P2` to implement the end-to-end Tenant Foundation, Testcontainers RLS isolation suite, NetArchTest boundary rules, and Playwright tenant-switching tests.
   - Do **not** proceed to `P3` until every Release 1 Acceptance Criterion is marked `PASS` with real test output.
4. **Iterate Through Releases 2–4 (`P3` → `P4` → `P5`):**
   - Execute one phase per clean agent session. Each phase includes explicit scope boundaries, implementation tasks, and mandatory Release Completion Gates.
