# PHASE 5 (P5): Release 4 Implementation — Super Admin Panel, Support Impersonation, Public Portals & White-Labeling

## Role & Objective
Act as a Principal Enterprise SaaS Architect and Full-Stack Engineer.
Read `@AGENTS.md`, `@docs/MASTER_REFERENCE_SPEC.md`, `@docs/releases/RELEASE_3_REPORT.md`, and invoke `modular-monolith-slice` and `postgres-rls-efcore`.

Your objective in **Phase 5** is to complete the **Enterprise & Multi-Product Extensibility Layer (Release 4)**:
1. **Isolated Platform Super Admin Panel** (`/platform-admin` UI + `/api/v1/platform/*` APIs strictly separated from tenant routes).
2. **Audited, Time-Limited Support Impersonation** (Zero silent impersonation, mandatory reason, 15–30 min TTL, persistent banner, sensitive-action blocks).
3. **Controlled Public Read Portals** (`/api/v1/public/{orgSlug}/...` with read-only RLS policy for public price lists, visitor passes, or public status boards).
4. **White-Label Branding & Custom Domain Mapping** (Per-tenant logo, CSS theme tokens, email sender branding, custom domain verification).
5. **Advanced Feature Rollouts & Usage-Based Billing Extensions** (Canary/A/B experiment bucketing, metered overage billing records).

---

## 1. Backend Implementation Tasks

### A. Isolated Platform Super Admin APIs (`/api/v1/platform/*`)
- Enforce `PlatformSuperAdmin` / `PlatformSupportAdmin` policy + **Mandatory MFA** on every `/api/v1/platform/*` endpoint.
- **Platform Dashboard Metrics (Real DB Aggregations via Dapper/EF Core):**
  - Total/Active/Suspended organizations, Total/Active users, New registrations, Real MRR & ARR computed from active `subscriptions` + `invoices`, Trial orgs, Failed payments, API usage, and System Health.
- **Platform Operations:**
  - Search/filter/create/edit/suspend/reactivate organizations; enforce retention-policy deletion workflow (`Active → Suspended → PendingDeletion → Anonymized`).
  - Search platform users, view cross-tenant memberships, suspend/reactivate accounts, global session revocation.
  - Plan catalog CRUD (create/edit/archive plans, limits, entitlements), payment event inspector, global feature flags, system announcements, and maintenance mode toggle.
  - Record all privileged actions in immutable `admin_activity_logs`.

### B. Controlled Support Impersonation
- **Endpoint:** `POST /api/v1/platform/impersonation/start` (requires `platform.impersonate` permission, target `userId`, target `organizationId`, and non-empty `reason`).
- Issue a short-lived (max 30 min) impersonation token/session containing both `sub` (target user) and `act` (actor admin ID).
- **Hard Restrictions:** Block password changes, MFA resets, API key creation, billing card changes, and org deletion during impersonation. Log `IMPERSONATION_STARTED` and `IMPERSONATION_ENDED` in both `admin_activity_logs` and tenant `audit_logs`.

### C. Controlled Public Read Portals (Multi-Product Extensibility)
- Implement `/api/v1/public/{orgSlug}/...` middleware that resolves `orgSlug` to `tenant_id` (only when `organization.status == Active`) and binds a restricted read-only DB context (`SET LOCAL app.public_tenant_id = '<uuid>'`).
- Add PostgreSQL RLS read policies strictly on explicitly public-enabled tables/views (e.g., `is_public = true`) so unauthenticated portals (Store Price Lists, BMS Visitor Pass verification, Public Roadmaps) can read published records without ever accessing private tenant tables.

### D. White-Label Branding & Custom Domains
- Extend `organization_settings` with `brand_primary_color`, `brand_accent_color`, `logo_url`, `favicon_url`, `custom_domain`, `domain_verification_token`, `domain_verified_at`, and custom email sender display name.
- Add domain resolution middleware mapping verified `Host` headers to `organization_slug` with `HybridCache` lookup.

### E. Metered Usage Billing & Canary/A/B Flag Rollouts
- Extend `FeatureFlags` with deterministic MurmurHash3/SHA-256 user/tenant bucketing (`0–99`) for percentage rollouts and A/B variants, plus evaluation telemetry.
- Extend `Billing` with metered usage aggregation jobs reporting overage quantities to Stripe/Razorpay at billing cycle close.

---

## 2. Frontend Implementation Tasks

- **Super Admin Panel (`frontend/src/app/(platform-admin)/`):**
  - Completely separate layout, navigation, and query namespace (`['platform', ...]`).
  - Executive KPI & MRR/ARR dashboard (Recharts), Organizations directory & lifecycle actions, Users & Security incident manager, Plans & Feature Flags manager, System Announcements banner manager.
- **Persistent Impersonation Banner:** High-contrast top banner showing *"Support Impersonation Active: Viewing as {User} in {Org} (Expires in MM:SS)"* with an immediate **Exit Impersonation** button.
- **White-Label Theme Provider:** Dynamically injects tenant CSS custom properties (`--primary`, `--accent`) and logo when inside a branded tenant workspace or custom domain.
- **Organization Branding Settings (`/org/[slug]/settings/branding`):** Color pickers, logo upload (via S3 signed URL), and custom domain DNS TXT verification UI.

---

## 3. Mandatory Release 4 Verification & Acceptance Tests

1. **Privilege Boundary Test:** Verify an `OrganizationOwner` receives `403 Forbidden` on every `/api/v1/platform/*` route, and a `PlatformSuperAdmin` without MFA is blocked.
2. **Support Impersonation Audit & Restriction Test:** Start impersonation with a reason → verify banner renders, sensitive actions (password/billing/delete) return `403`, and both `admin_activity_logs` and tenant `audit_logs` record the exact admin actor (`act`).
3. **Public Portal RLS Isolation Test:** Query `/api/v1/public/{orgSlug}/...` without authentication → verify only `is_public = true` records for that slug return, and private tenant tables remain 100% inaccessible.
4. **White-Label & Custom Domain Test:** Configure tenant branding colors and custom domain → verify theme tokens apply and unknown/unverified domains are rejected.
5. **Full Regression Gate:** Re-run the entire Release 1 + Release 2 + Release 3 + Release 4 automated test suites (`dotnet test`, `NetArchTest`, `Testcontainers`, `Vitest`, `Playwright`).

Publish **`docs/releases/RELEASE_4_REPORT.md`** and update **`docs/architecture.md`** and **`CHANGELOG.md`**.
