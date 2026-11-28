# Release 1 RBAC & Permission Matrix

**Single Source of Truth:** C# static `PermissionCatalog` synced to PostgreSQL `permissions` table on startup.  
**Convention:** `module.action`

---

## 1. Release 1 `PermissionCatalog`

| Permission Key | Module | Description |
| :--- | :--- | :--- |
| `org.read` | `org` | View organization profile and settings |
| `org.update` | `org` | Update organization name, slug, and settings |
| `scopes.read` | `scopes` | View hierarchical sub-scopes |
| `scopes.create` | `scopes` | Create new sub-scopes |
| `scopes.update` | `scopes` | Rename, move, or archive sub-scopes |
| `scopes.delete` | `scopes` | Soft-delete archived sub-scopes |
| `members.read` | `members` | List and inspect organization members |
| `members.remove` | `members` | Remove a member from the organization |
| `invitations.read` | `invitations` | View pending/past organization invitations |
| `invitations.create` | `invitations` | Send new organization invitations |
| `invitations.revoke` | `invitations` | Resend or cancel pending invitations |
| `roles.read` | `roles` | View roles and assigned permissions |
| `roles.manage` | `roles` | Create, edit, and delete custom roles |
| `roles.assign` | `roles` | Assign or revoke roles on memberships |
| `audit.read` | `audit` | Query and inspect tenant audit logs |
| `platform.orgs.manage` | `platform` | Suspend or reactivate organizations (Global Platform only) |
| `platform.orgs.read` | `platform` | Inspect organization status across tenants (Global Platform only) |

---

## 2. Default Role Permission Matrix

### 2.1 Global Platform Roles (`users.platform_role`)

| Permission | `PlatformSuperAdmin` | `PlatformSupportAdmin` |
| :--- | :---: | :---: |
| `platform.orgs.read` | Yes | Yes |
| `platform.orgs.manage` | Yes | No |

### 2.2 Tenant System Roles (Seeded per Organization)

| Permission | `OrganizationOwner` | `OrganizationAdmin` | `Manager` | `Member` | `Viewer` |
| :--- | :---: | :---: | :---: | :---: | :---: |
| `org.read` | Yes | Yes | Yes | Yes | Yes |
| `org.update` | Yes | Yes | No | No | No |
| `scopes.read` | Yes | Yes | Yes | Yes | Yes |
| `scopes.create` | Yes | Yes | Yes | No | No |
| `scopes.update` | Yes | Yes | Yes | No | No |
| `scopes.delete` | Yes | Yes | No | No | No |
| `members.read` | Yes | Yes | Yes | Yes | Yes |
| `members.remove` | Yes | Yes | No | No | No |
| `invitations.read` | Yes | Yes | Yes | No | No |
| `invitations.create` | Yes | Yes | Yes | No | No |
| `invitations.revoke` | Yes | Yes | No | No | No |
| `roles.read` | Yes | Yes | Yes | No | No |
| `roles.manage` | Yes | Yes | No | No | No |
| `roles.assign` | Yes | Yes | No | No | No |
| `audit.read` | Yes | Yes | No | No | No |

---

## 3. Policy Rules & Security Guardrails

1. **System Role Immutability:** `is_system_role = true` roles (`OrganizationOwner`, `OrganizationAdmin`, `Manager`, `Member`, `Viewer`) cannot be renamed, deleted, or have their permission sets modified via the API.
2. **Anti-Privilege-Escalation:**
   - When creating or updating a custom role, every requested `permission_key` MUST be in the actor's own effective permissions (`403 Forbidden`, `rbac.privilege_escalation_denied`).
   - When assigning a role to a member (or inviting with a role), the target role's permissions MUST be a subset of the actor's effective permissions.
3. **Last-Owner Protection:**
   - `OrganizationOwner` can only be assigned at the organization level (`scope_id IS NULL`).
   - Any operation that removes a member, revokes `OrganizationOwner`, or deletes/suspends an owner must verify that at least **one other active `OrganizationOwner`** remains in the organization. Otherwise reject with `409 Conflict` (`rbac.last_owner_protected`).
4. **Ownership Transfer:**
   - Only an existing `OrganizationOwner` may promote another active member to `OrganizationOwner` and optionally step down, executed atomically inside a single transaction.
5. **Sub-Scope Inheritance:**
   - Organization-level assignments (`scope_id IS NULL`) apply to the entire org and every `tenant_scope`.
   - Sub-scope assignments (`scope_id = S`) apply to `S` and all descendant scopes where `descendant.path LIKE S.path || '%'`.
6. **Suspended Organization Lockout:**
   - When `organization.status == 'Suspended'`, all mutating endpoints (`POST`, `PUT`, `PATCH`, `DELETE`) under `/api/v1/organizations/{organizationId}/...` return `403 Forbidden` (`org.suspended`), while `GET` endpoints remain readable unless revoked.
