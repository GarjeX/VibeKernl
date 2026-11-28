# CLAUDE.md

Claude Code entrypoint for the **Enterprise Multi-Tenant SaaS Platform**.

## Core References
- **Canonical Rulebook:** `@AGENTS.md`
- **Master Reference Spec:** `@docs/MASTER_REFERENCE_SPEC.md`
- **Skills Catalog:** `.agents/skills/` (mirrored in `.claude/skills/`)
  - `postgres-rls-efcore`
  - `modular-monolith-slice`
  - `nextjs-tenant-switching`
  - `idempotent-billing-webhooks`
  - `ssrf-safe-connectors`

## Claude Code Operating Rules
1. Read `@AGENTS.md` and the active phase prompt before writing any code.
2. Follow all Non-Negotiable Invariants in `@AGENTS.md` (strict PostgreSQL RLS with `saas_app_user` + `SET LOCAL`, Wolverine transactional outbox, frontend `requestOrgId` in-flight isolation, modular monolith boundaries).
3. Load the matching skill `SKILL.md` whenever working on RLS, module slices, tenant switching, billing webhooks, or outbound HTTP connectors.
4. Never report a task or release complete without running the exact verification commands in `@AGENTS.md` and writing a release report in `docs/releases/`.
