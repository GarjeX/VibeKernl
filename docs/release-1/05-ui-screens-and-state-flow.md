# Release 1 UI Screens & State Flow

**Framework:** Next.js 16 App Router + React 19 + TypeScript (`strict: true`) + Tailwind CSS v4 + `shadcn/ui` + TanStack Query v5 + Zustand v5 + `openapi-fetch`.

---

## 1. App Router Route Groups & Screen Inventory

| Route Group | Path | Screen | Auth / Permission Guard | Primary API Endpoints |
| :--- | :--- | :--- | :--- | :--- |
| `(public)` | `/` | Landing / Redirect to Dashboard or Login | Public | — |
| `(public)` | `/invitations/accept` | Accept or Reject Org Invitation | Authenticated (redirects to `/login?next=...` if anon) | `POST /api/v1/invitations/accept`, `POST /api/v1/invitations/reject` |
| `(auth)` | `/login` | Sign In | Anonymous | `POST /api/v1/auth/login` |
| `(auth)` | `/signup` | Create Account | Anonymous | `POST /api/v1/auth/signup` |
| `(auth)` | `/verify-email` | Email Verification Handler | Anonymous | `POST /api/v1/auth/verify-email` |
| `(auth)` | `/forgot-password` | Request Password Reset | Anonymous | `POST /api/v1/auth/forgot-password` |
| `(auth)` | `/reset-password` | Set New Password | Anonymous | `POST /api/v1/auth/reset-password` |
| `(auth)` | `/mfa-challenge` | TOTP / Backup Code Challenge | Pending MFA | `POST /api/v1/auth/mfa/challenge` |
| `(dashboard)` | `/onboarding` | Create First Organization | Authenticated (0 orgs) | `POST /api/v1/organizations` |
| `(dashboard)` | `/orgs/[orgId]` | Organization Overview | `org.read` | `GET /api/v1/organizations/{orgId}` |
| `(dashboard)` | `/orgs/[orgId]/scopes` | Hierarchical Sub-Scopes Tree/List | `scopes.read` (+ `scopes.create/update/delete`) | `GET/POST/PATCH/DELETE /api/v1/organizations/{orgId}/scopes` |
| `(dashboard)` | `/orgs/[orgId]/members` | Members & Invitations Management | `members.read` / `invitations.read` | `/members`, `/invitations` |
| `(dashboard)` | `/orgs/[orgId]/roles` | Roles & Permission Matrix Editor | `roles.read` (+ `roles.manage/assign`) | `/roles`, `/permissions` |
| `(dashboard)` | `/orgs/[orgId]/settings` | Organization Settings | `org.read` (`org.update` to edit) | `GET/PATCH /api/v1/organizations/{orgId}` |
| `(dashboard)` | `/orgs/[orgId]/audit-logs` | Audit Logs Viewer | `audit.read` | `GET /api/v1/organizations/{orgId}/audit-logs` |
| `(dashboard)` | `/account/security` | User Profile, Password, MFA & Sessions | Authenticated | `/users/me/*`, `/auth/mfa/*` |

---

## 2. Permission Guard Component (`<Can />`)

UI elements (buttons, tabs, nav items) are gated by `<Can permission="roles.manage">` reading `useTenantStore((s) => s.permissions)`, while the backend remains the authoritative enforcement layer.

---

## 3. Organization Switching & In-Flight Isolation Flow

```mermaid
sequenceDiagram
    actor User
    participant Switcher as OrgSwitcher UI
    participant Store as Zustand (useTenantStore)
    participant QC as TanStack QueryClient
    participant Hook as useTenantQuery (Org A)
    participant API as Backend API

    User->>Switcher: Select Org B
    Switcher->>Store: read previousOrgId (Org A)
    Switcher->>Store: setActiveTenant(Org B, null)
    Switcher->>QC: cancelQueries(['orgs', Org A])
    Switcher->>QC: removeQueries(['orgs', Org A])
    Switcher->>Switcher: navigate('/orgs/OrgB')

    Note over Hook,API: Edge Case: Org A request was already in flight<br/>and completes AFTER switch to Org B
    API-->>Hook: 200 OK (Org A payload)
    Hook->>Store: check requestOrgId (Org A) === activeOrgId (Org B)?
    Store-->>Hook: false (mismatch!)
    Hook-->>Hook: Discard response silently (do not update UI or cache)
```
