# PHASE 3 (P3): Release 2 Implementation — Billing, Entitlements, Quotas & Feature Flags

## Role & Objective
Act as a Principal Backend Engineer, Billing Systems Architect, and Full-Stack Engineer.
Read `@AGENTS.md`, `@docs/MASTER_REFERENCE_SPEC.md`, `@docs/releases/RELEASE_1_REPORT.md`, and invoke the `idempotent-billing-webhooks` and `modular-monolith-slice` skills.

Your objective in **Phase 3** is to implement **Release 2 (SaaS Controls)** on top of the verified Release 1 foundation:
1. **Subscription & Billing Management** (`Billing` module with Stripe + Razorpay provider abstraction and order-safe webhook processing).
2. **Plan Entitlements & Atomic Usage Quotas** (`Usage` module with concurrent-safe PostgreSQL counters).
3. **Centralized Feature Flags** (`FeatureFlags` module with `HybridCache` L1/L2 invalidation and strict independence from RBAC).
4. **Notification Infrastructure** (`Notifications` module supporting In-App real-time/polled feed + Email templates via Wolverine outbox).

**Strict Scope Guardrail:** Do **NOT** implement third-party integrations catalog (Slack/GitHub/Tally), outbound customer webhooks, SignalR hub, Security Center dashboard, or Super Admin UI in this phase (scheduled for Phases 4–5).

---

## 1. Backend Implementation Tasks

### A. `Billing` Module (Stripe & Razorpay + Order-Safe Webhooks)
- **Tables (with PostgreSQL RLS):** `plans` (Global), `subscriptions` (Tenant), `invoices` (Tenant), `payment_events` (Global/Tenant audit log with unique `(provider, provider_event_id)`).
- **Plans:** Seed `Free`, `Basic`, `Professional`, and `Enterprise` plans with monthly/annual pricing, trial configuration, feature entitlements (`JSONB`), and quota limits (`JSONB`).
- **Provider Abstraction (`IBillingProvider`):**
  - Implement `StripeBillingProvider` and `RazorpayBillingProvider` supporting checkout session / subscription creation, plan upgrades/downgrades, cancellation, payment method portal links, and server-side webhook signature verification (`Stripe-Signature` and `X-Razorpay-Signature`).
- **Idempotent & Order-Safe Webhook Processor:**
  - Persist raw event in `payment_events` first; return `200 OK` immediately if `(provider, provider_event_id)` already processed.
  - Lock tenant subscription row (`SELECT ... FOR UPDATE`), compare `provider_event_created_at` (and `subscription_version` where supported) against `subscriptions.last_provider_event_at`.
  - If incoming event is older than current subscription state, mark `payment_events.status = 'IgnoredStale'` and commit without mutating subscription state.
  - Implement a **Reconciliation Job / Endpoint** that fetches authoritative subscription state directly from Stripe/Razorpay APIs to heal missed or out-of-order states.

### B. `Usage` & Entitlements Module (Atomic Quotas)
- **Tables (with RLS):** `usage_counters` (`tenant_id, metric_key, period_start, period_end, current_value, limit_value`), `usage_records` (monthly partitioned).
- **Metrics:** `users`, `sub_scopes`, `storage_bytes`, `api_requests`, `background_jobs`.
- **Atomic Enforcement Service (`IQuotaService`):**
  - Execute atomic SQL updates (`UPDATE usage_counters SET current_value = current_value + @delta WHERE tenant_id = @tid AND metric_key = @key AND (limit_value IS NULL OR current_value + @delta <= limit_value)`).
  - Throw structured RFC 9457 `402 Payment Required` / `429 Quota Exceeded` problem details when limits are hit.
  - Hook `IQuotaService` into existing Release 1 `Memberships` (user seat limit) and `Scopes` (project/branch limit) operations.
  - Emit threshold warning events (80%, 95%, 100%) to the `Notifications` module.

### C. `FeatureFlags` Module
- **Tables:** `feature_flags` (Global), `feature_flag_rules` (Tenant/Plan/Percentage/Environment targeting), `feature_flag_history` (Audit).
- **Evaluation Pipeline (Server-Side Authoritative):**
  1. Authenticate actor → 2. Verify active membership → 3. Check RBAC `module.action` → 4. Check Plan Entitlement/Quota → 5. Evaluate Feature Flag (`Organization Override > Plan Targeting > Percentage Rollout > Global Default`).
  - **Invariant:** A feature flag MUST NEVER bypass RBAC permissions or plan quotas.
- **Caching:** Cache flag definitions in `HybridCache` with immediate invalidation via Wolverine event on flag update.

### D. `Notifications` Module
- **Tables (with RLS):** `notifications`, `notification_preferences`, `notification_deliveries`.
- **Channels:** In-App notifications (list, unread badge count, mark read, mark all read, delete) + Email delivery via Wolverine outbox with retry & delivery history tracking.

---

## 2. Frontend Implementation Tasks

- **Billing & Plans Page (`/org/[slug]/billing`):** Current plan summary, trial countdown, monthly/annual toggle, upgrade/downgrade checkout flow, invoice history table, and billing portal redirect.
- **Usage & Quotas Dashboard (`/org/[slug]/usage`):** Recharts visualizations for seat usage, storage, API calls, and quota warning banners.
- **Notification Center:** Topbar bell icon with unread count, dropdown drawer, mark-as-read actions, and `/settings/notifications` preference toggles.
- **Feature Flag Hook (`useFeatureFlag(flagKey)`):** Tenant-scoped TanStack Query hook respecting org-switching isolation.

---

## 3. Mandatory Release 2 Verification & Acceptance Tests

Write and execute automated tests proving every criterion:
1. **Billing Idempotency Test:** Replay identical Stripe & Razorpay webhook payloads 3x concurrently → verify subscription state changes once and only 1 invoice/audit record is created.
2. **Billing Out-of-Order Test:** Deliver `subscription.updated (Active, T=200)` followed by delayed `subscription.updated (PastDue, T=100)` → verify state remains `Active` and delayed event is marked `IgnoredStale`.
3. **Billing Transaction Failure & Retry Test:** Simulate DB failure mid-processing → verify rollback and clean retry on subsequent webhook delivery.
4. **Atomic Quota Concurrency Test:** Fire 10 parallel member-invite or resource-creation requests when 2 seats remain → verify exactly 2 succeed and 8 fail with `QuotaExceeded`.
5. **Feature Flag Independence Test:** Enable a feature flag for a `Viewer` role lacking `billing.manage` → verify API still returns `403 Forbidden`.
6. **Cross-Tenant Isolation:** Verify Tenant A cannot view Tenant B's invoices, usage counters, or notifications.

Publish **`docs/releases/RELEASE_2_REPORT.md`** with actual test outputs (`PASS`/`FAIL`/`OPEN`) and stop.
