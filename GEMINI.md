# GEMINI.md

Gemini CLI / Antigravity entrypoint for the **Enterprise Multi-Tenant SaaS Platform**.

## Core References
- **Canonical Rulebook:** `@AGENTS.md`
- **Master Reference Spec:** `@docs/MASTER_REFERENCE_SPEC.md`
- **Skills Catalog:** `.agents/skills/`
  - `postgres-rls-efcore`
  - `modular-monolith-slice`
  - `nextjs-tenant-switching`
  - `idempotent-billing-webhooks`
  - `ssrf-safe-connectors`

## Gemini / Antigravity Operating Rules
1. Read `@AGENTS.md` and the active phase prompt before planning or editing.
2. Enforce all Non-Negotiable Invariants in `@AGENTS.md` (strict PostgreSQL RLS with `saas_app_user` + `SET LOCAL`, Wolverine transactional outbox, frontend `requestOrgId` in-flight isolation, modular monolith boundaries).
3. Load the relevant `.agents/skills/*/SKILL.md` before implementing RLS, module slices, tenant switching, billing webhooks, or SSRF-safe connectors.
4. Execute every build, architecture test, integration test, and frontend check in `@AGENTS.md` and record observed results in `docs/releases/` before claiming completion.
