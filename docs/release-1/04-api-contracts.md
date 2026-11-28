# Release 1 API Contracts (OpenAPI v1)

**Base Path:** `/api/v1`  
**Error Format:** RFC 9457 `application/problem+json` (`type`, `title`, `status`, `detail`, `traceId`, `errorCode`, `errors?`)  
**Pagination Envelope:** `PagedResponse<T>(items, page, pageSize, totalCount, totalPages)` (default `page=1`, `pageSize=25`, max `pageSize=100`).

---

## 1. Auth Endpoints (`/api/v1/auth`)

| Method | Path | Auth | Request DTO | Response DTO (`2xx`) |
| :--- | :--- | :--- | :--- | :--- |
| `POST` | `/auth/signup` | Anonymous | `{ email, password, firstName, lastName }` | `201`: `{ userId, email, verificationRequired: true }` |
| `POST` | `/auth/verify-email` | Anonymous | `{ token }` | `200`: `{ verified: true }` |
| `POST` | `/auth/login` | Anonymous | `{ email, password }` | `200`: `{ accessToken, expiresIn, mfaRequired, mfaChallengeToken?, user }` + `Set-Cookie: refresh_token` |
| `POST` | `/auth/mfa/challenge` | Anonymous | `{ mfaChallengeToken, code }` (TOTP or backup code) | `200`: `{ accessToken, expiresIn, user }` + `Set-Cookie: refresh_token` |
| `POST` | `/auth/refresh` | Cookie + `X-CSRF-Protection: 1` | *(empty)* | `200`: `{ accessToken, expiresIn }` + rotated `Set-Cookie: refresh_token` |
| `POST` | `/auth/logout` | Cookie + `X-CSRF-Protection: 1` | *(empty)* | `204 No Content` (clears cookie, revokes session) |
| `POST` | `/auth/forgot-password` | Anonymous | `{ email }` | `202 Accepted` (always 202 to prevent email enumeration) |
| `POST` | `/auth/reset-password` | Anonymous | `{ token, newPassword }` | `200`: `{ reset: true }` |
| `POST` | `/auth/mfa/setup` | Bearer | *(empty)* | `200`: `{ secret, otpauthUri }` |
| `POST` | `/auth/mfa/enable` | Bearer | `{ code }` | `200`: `{ enabled: true, backupCodes: string[] }` |
| `POST` | `/auth/mfa/disable` | Bearer | `{ password, code }` | `200`: `{ disabled: true }` |

---

## 2. Current User Endpoints (`/api/v1/users/me`)

| Method | Path | Auth | Request DTO | Response DTO (`2xx`) |
| :--- | :--- | :--- | :--- | :--- |
| `GET` | `/users/me` | Bearer | — | `200`: `{ id, email, status, emailVerified, mfaEnabled, profile }` |
| `PATCH` | `/users/me/profile` | Bearer | `{ firstName, lastName, phone?, avatarUrl?, jobTitle?, department?, timezone, language }` | `200`: `UserProfileDto` |
| `POST` | `/users/me/change-password` | Bearer | `{ currentPassword, newPassword }` | `204 No Content` |
| `GET` | `/users/me/sessions` | Bearer | — | `200`: `SessionDto[]` (`id, ipAddress, userAgent, lastSeenAt, expiresAt, isCurrent`) |
| `DELETE` | `/users/me/sessions/{sessionId}` | Bearer | — | `204 No Content` |
| `DELETE` | `/users/me/sessions` | Bearer | — | `204 No Content` (revokes all other sessions) |
| `DELETE` | `/users/me` | Bearer | `{ password }` | `202 Accepted` (sets `status = PendingDeletion`, `deleted_at = now()`) |

---

## 3. Organizations & Sub-Scopes Endpoints (`/api/v1/organizations`)

| Method | Path | Permission | Request DTO | Response DTO (`2xx`) |
| :--- | :--- | :--- | :--- | :--- |
| `GET` | `/organizations` | Bearer | — | `200`: `OrganizationSummaryDto[]` (`id, name, slug, status, roles[]`) |
| `POST` | `/organizations` | Bearer | `{ name, slug }` | `201`: `OrganizationDto` (auto-seeds system roles + `OrganizationOwner` membership) |
| `GET` | `/organizations/{organizationId}` | `org.read` | — | `200`: `OrganizationDto` (`id, name, slug, status, settings, createdAt`) |
| `PATCH` | `/organizations/{organizationId}` | `org.update` | `{ name, slug, settings? }` | `200`: `OrganizationDto` |
| `GET` | `/organizations/{organizationId}/scopes` | `scopes.read` | `?includeArchived=false` | `200`: `TenantScopeDto[]` (`id, parentScopeId, scopeType, name, code, path, depth, isArchived`) |
| `POST` | `/organizations/{organizationId}/scopes` | `scopes.create` | `{ parentScopeId?, scopeType, name, code }` | `201`: `TenantScopeDto` |
| `PATCH` | `/organizations/{organizationId}/scopes/{scopeId}` | `scopes.update` | `{ name, parentScopeId?, isArchived? }` | `200`: `TenantScopeDto` |
| `DELETE` | `/organizations/{organizationId}/scopes/{scopeId}` | `scopes.delete` | — | `204 No Content` (soft-delete; requires `isArchived = true` and no active children) |

---

## 4. Members & Invitations Endpoints

| Method | Path | Permission | Request DTO | Response DTO (`2xx`) |
| :--- | :--- | :--- | :--- | :--- |
| `GET` | `/organizations/{organizationId}/members` | `members.read` | `?search=&roleId=&scopeId=&page=1&pageSize=25` | `200`: `PagedResponse<MemberDto>` (`membershipId, userId, email, fullName, status, roles[]`) |
| `DELETE` | `/organizations/{organizationId}/members/{membershipId}` | `members.remove` | — | `204 No Content` (last-owner protected) |
| `GET` | `/organizations/{organizationId}/invitations` | `invitations.read` | `?status=&page=1&pageSize=25` | `200`: `PagedResponse<InvitationDto>` |
| `POST` | `/organizations/{organizationId}/invitations` | `invitations.create` | `{ email, roleId, scopeId? }` | `201`: `InvitationDto` (dispatches Wolverine outbox email) |
| `POST` | `/organizations/{organizationId}/invitations/{invitationId}/resend` | `invitations.revoke` | — | `200`: `InvitationDto` (rotates token & extends `expiresAt`) |
| `DELETE` | `/organizations/{organizationId}/invitations/{invitationId}` | `invitations.revoke` | — | `204 No Content` (sets `status = Cancelled`) |
| `POST` | `/invitations/accept` | Bearer | `{ token }` | `200`: `{ organizationId, membershipId }` |
| `POST` | `/invitations/reject` | Bearer | `{ token }` | `200`: `{ rejected: true }` |

---

## 5. RBAC & Roles Endpoints

| Method | Path | Permission | Request DTO | Response DTO (`2xx`) |
| :--- | :--- | :--- | :--- | :--- |
| `GET` | `/organizations/{organizationId}/permissions` | `roles.read` | — | `200`: `PermissionDto[]` (`key, module, description`) |
| `GET` | `/organizations/{organizationId}/roles` | `roles.read` | — | `200`: `RoleDto[]` (`id, name, description, isSystemRole, permissions[]`) |
| `POST` | `/organizations/{organizationId}/roles` | `roles.manage` | `{ name, description?, permissionKeys[] }` | `201`: `RoleDto` |
| `PATCH` | `/organizations/{organizationId}/roles/{roleId}` | `roles.manage` | `{ name, description?, permissionKeys[] }` | `200`: `RoleDto` |
| `DELETE` | `/organizations/{organizationId}/roles/{roleId}` | `roles.manage` | — | `204 No Content` (system roles blocked) |
| `PUT` | `/organizations/{organizationId}/members/{membershipId}/roles` | `roles.assign` | `{ assignments: [{ roleId, scopeId? }] }` | `200`: `MemberRoleDto[]` (anti-escalation & last-owner checked) |

---

## 6. Audit Logs & Platform Endpoints

| Method | Path | Permission | Request DTO | Response DTO (`2xx`) |
| :--- | :--- | :--- | :--- | :--- |
| `GET` | `/organizations/{organizationId}/audit-logs` | `audit.read` | `?action=&actorUserId=&scopeId=&from=&to=&page=1&pageSize=25` | `200`: `PagedResponse<AuditLogDto>` |
| `PATCH` | `/platform/organizations/{organizationId}/status` | `platform.orgs.manage` | `{ status: 'Active' \| 'Suspended', reason }` | `200`: `{ organizationId, status }` |

---

## 7. Standard RFC 9457 `errorCode` Values

- `auth.invalid_credentials` (`401`), `auth.account_locked` (`423`), `auth.email_not_verified` (`403`), `auth.mfa_required` (`200` flag / `401` invalid code), `auth.token_reuse_detected` (`401`)
- `tenant.membership_not_found` (`403`), `org.suspended` (`403`), `org.slug_conflict` (`409`)
- `invitation.invalid_or_expired` (`400`), `invitation.already_used` (`409`), `invitation.email_mismatch` (`403`)
- `rbac.permission_denied` (`403`), `rbac.privilege_escalation_denied` (`403`), `rbac.last_owner_protected` (`409`), `rbac.system_role_immutable` (`409`)
