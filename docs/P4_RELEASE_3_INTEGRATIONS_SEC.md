# PHASE 4 (P4): Release 3 Implementation — Integrations, Webhooks, SignalR Hub, Security Center & Onboarding

## Role & Objective
Act as a Principal Security Architect, Integrations Engineer, and Full-Stack Engineer.
Read `@AGENTS.md`, `@docs/MASTER_REFERENCE_SPEC.md`, `@docs/releases/RELEASE_2_REPORT.md`, and invoke the `ssrf-safe-connectors` and `modular-monolith-slice` skills.

Your objective in **Phase 4** is to implement **Release 3 (Integrations, Real-Time & Security Operations)**:
1. **Capability-Based Integrations Framework** (supporting both **Cloud OAuth/REST** connectors and **On-Premise Push/Agent Ingestion** for local systems like Tally/biometric devices).
2. **Customer API Keys & Outbound Webhooks** (with HMAC-SHA256 signing, secret rotation, delivery logs, and socket-level SSRF protection).
3. **Tenant-Scoped Real-Time Event Hub** (ASP.NET Core SignalR + Redis/Valkey backplane).
4. **Centralized Security Center** (User & Organization security policies, mandatory MFA enforcement, IP/domain restrictions, standardized `SecurityEvents`, incident tracking).
5. **Configurable Resumable Onboarding System** (User & Organization checklists, workflow definitions, progress persistence).

**Strict Scope Guardrail:** Do **NOT** build the global Super Admin UI panel, support impersonation, white-label custom domains, or A/B experimentation analytics yet (reserved for Phase 5).

---

## 1. Backend Implementation Tasks

### A. `Integrations` Module (Cloud + On-Premise Push Ingestion)
- **Tables:** `integration_providers` (Global), `integration_connections` (Tenant + RLS), `integration_credentials` (Tenant + RLS, encrypted at rest via ASP.NET Core Data Protection / AES-256-GCM), `integration_sync_logs` (Tenant + RLS).
- **Capability Interfaces:**
  - `IOAuthConnector`, `IPullSyncConnector`, `IWebhookReceiverConnector`, `IPushAgentConnector`.
- **Two Reference Connectors to Build:**
  1. **Cloud Connector (e.g., Slack or GitHub):** Full OAuth2 authorization code + state validation, encrypted token storage, test-connection endpoint, and background sync job with exponential backoff & dead-letter handling.
  2. **On-Premise Push/Agent Ingestion Endpoint (`/api/v1/organizations/{organizationId}/ingest/{streamKey}`):** Authenticated via scoped API key (`ingest:write`), payload deduplication hash, schema validation, and Wolverine background processing (designed for local Tally agents, attendance devices, and IoT gateways).
- **Credential Revocation Safety:** Every queued sync job MUST re-verify `connection.status == Connected` and active org status immediately before decrypting credentials or executing outbound calls.

### B. `APIKeys` & `Webhooks` Modules (SSRF-Hardened)
- **API Keys:** Prefix-identifiable keys (`sk_live_...`), SHA-256 hashed storage, raw secret displayed **only once** at creation, scoped permissions (`module.action`), expiration date, per-key rate limiting, last-used tracking, and instant revocation.
- **Outbound Webhooks:**
  - Endpoint CRUD, event topic subscriptions, HMAC-SHA256 signature headers (`X-Webhook-Signature`, `X-Webhook-Timestamp`, `X-Webhook-Delivery-Id`), secret rotation with grace period, manual retry, and `webhook_deliveries` history.
  - **SSRF Protection (`ssrf-safe-connectors` skill):** Enforce socket-level IP validation (`SocketsHttpHandler.ConnectCallback`) blocking loopback, private RFC1918, link-local, and cloud metadata IPs (`169.254.169.254`) on both webhook delivery and custom REST connectors, with `AllowAutoRedirect = false`.

### C. `Realtime` Module (ASP.NET Core SignalR + Valkey Backplane)
- Configure SignalR hub `/hubs/tenant` backed by Valkey/Redis.
- Authenticate WebSocket handshake, verify active membership, join `org:{orgId}` (and `org:{orgId}:scope:{scopeId}`), and force-disconnect active connections when a user is removed or an organization is suspended.

### D. `Security` Module (Centralized Security Center)
- **Tables (with RLS):** `organization_security_policies` (mandatory MFA, session timeout, password policy, allowed email domains, IP CIDR allowlist), `security_events` (immutable standardized types: `LOGIN_SUCCESS`, `LOGIN_FAILED`, `MFA_ENABLED`, `SESSION_REVOKED`, `API_KEY_CREATED`, `SUSPICIOUS_LOGIN`, `ROLE_CHANGED`, etc.), `security_incidents`, `trusted_devices`.
- Enforce org-level `mandatory_mfa` and `allowed_email_domains` during login and invitation acceptance.

### E. `Onboarding` Module
- **Tables:** `onboarding_flows`, `onboarding_steps`, `onboarding_progress` (Tenant + RLS), `onboarding_step_completions`.
- Resumable user & organization onboarding state machine tracking completion percentage, skipped steps, and automatic step completion when domain actions occur (e.g., first member invited, first integration connected).

---

## 2. Frontend Implementation Tasks

- **Integrations Catalog & Detail Drawer (`/org/[slug]/integrations`):** Browse providers, connect OAuth or configure Push Agent credentials, test connection, inspect sync logs, retry failed syncs, disconnect.
- **Developer Settings (`/org/[slug]/developers/api-keys` & `/webhooks`):** One-time API key reveal modal, webhook endpoint setup, delivery payload/response inspector, secret rotation.
- **Security Center (`/org/[slug]/security`):** Org security policies form (Mandatory MFA toggle, allowed email domains, IP allowlist), Security Events audit feed, active sessions & suspicious login alerts.
- **Onboarding Checklist Widget:** Persistent, dismissible/resumable Getting Started progress card in the dashboard shell + dedicated `/onboarding` wizard.
- **SignalR Client Provider:** Tenant-aware SignalR hook that automatically disconnects/reconnects when `activeOrgId` changes in Zustand.

---

## 3. Mandatory Release 3 Verification & Acceptance Tests

1. **SSRF Protection Test:** Attempt to register and trigger a webhook pointing to `http://127.0.0.1`, `http://169.254.169.254/latest/meta-data/`, and `http://10.0.0.5` → verify all are blocked at connection time and logged as blocked SSRF attempts.
2. **Credential Revocation Race Test:** Enqueue a background integration sync job, revoke/disconnect the integration before execution → verify the worker aborts without using revoked credentials.
3. **Push Agent Ingestion Idempotency Test:** Send duplicate signed batch payloads from a simulated local agent → verify deduplication and clean ingestion history.
4. **Mandatory MFA Policy Test:** Enable `mandatory_mfa = true` on Organization A → verify a non-MFA member is gated into MFA enrollment before accessing Organization A endpoints while still able to access Organization B (where MFA is optional).
5. **Onboarding Persistence Test:** Complete 2 of 5 onboarding steps, log out, log back in → verify exact step progress resumes.

Publish **`docs/releases/RELEASE_3_REPORT.md`** with actual test outputs (`PASS`/`FAIL`/`OPEN`) and stop.
