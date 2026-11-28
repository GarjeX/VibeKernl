# Release 1 Database ERD & PostgreSQL 18 Row-Level Security (RLS)

**Database Engine:** PostgreSQL 18+ (`UUIDv7` primary keys, `JSONB`, `TIMESTAMPTZ`, declarative monthly partitioning)  
**Roles:** `saas_migrator` (table owner, migrations only) | `saas_app_user` (runtime app user, `NOBYPASSRLS`)

---

## 1. Entity-Relationship Diagram

```mermaid
erDiagram
    users ||--|| user_profiles : has
    users ||--o{ user_sessions : owns
    users ||--o{ refresh_tokens : holds
    users ||--o{ verification_tokens : receives
    users ||--o| two_factor_secrets : configures
    users ||--o{ organization_memberships : belongs_to

    organizations ||--o{ organization_memberships : has
    organizations ||--o{ tenant_scopes : partitions
    tenant_scopes ||--o{ tenant_scopes : nests
    organizations ||--o{ invitations : issues
    organizations ||--o{ roles : defines
    organizations ||--o{ tenant_sequences : tracks
    organizations ||--o{ audit_logs : records

    roles ||--o{ role_permissions : grants
    permissions ||--o{ role_permissions : mapped_to
    organization_memberships ||--o{ membership_roles : assigned
    roles ||--o{ membership_roles : granted_via
    tenant_scopes ||--o{ membership_roles : optional_scope
```

---

## 2. Table Classification & RLS Tiers

| Tier | RLS Mode | Tables |
| :--- | :--- | :--- |
| **Tier 1: Global Platform** | `NO RLS` | `users`, `user_profiles`, `user_sessions`, `refresh_tokens`, `verification_tokens`, `two_factor_secrets`, `login_attempts`, `permissions`, `wolverine_outgoing_envelopes`, `wolverine_incoming_envelopes` |
| **Tier 2: User-Bridge** | `ENABLE + FORCE RLS` (Dual Policy) | `organization_memberships` |
| **Tier 3: Strict Tenant** | `ENABLE + FORCE RLS` | `organizations`, `tenant_scopes`, `invitations`, `roles`, `role_permissions`, `membership_roles`, `tenant_sequences`, `audit_logs` |

---

## 3. Normalized PostgreSQL 18 Schema

> **Conventions:** All PKs use `UUID` generated via `Guid.CreateVersion7()` (UUIDv7). Soft-deletable tables include `deleted_at TIMESTAMPTZ NULL` and unique partial indexes `WHERE deleted_at IS NULL`.

### 3.1 Identity Tables (Tier 1: Global)

- **`users`**: `id UUID PK`, `email CITEXT NOT NULL`, `normalized_email VARCHAR(320) NOT NULL`, `password_hash TEXT NOT NULL`, `email_verified BOOLEAN NOT NULL DEFAULT FALSE`, `status VARCHAR(32) NOT NULL` (`Active`, `Suspended`, `PendingDeletion`), `failed_login_count INT NOT NULL DEFAULT 0`, `lockout_end_utc TIMESTAMPTZ NULL`, `is_platform_admin BOOLEAN NOT NULL DEFAULT FALSE`, `platform_role VARCHAR(64) NULL`, `created_at TIMESTAMPTZ NOT NULL`, `updated_at TIMESTAMPTZ NOT NULL`, `deleted_at TIMESTAMPTZ NULL`.
  - Unique partial index: `CREATE UNIQUE INDEX ux_users_normalized_email ON users (normalized_email) WHERE deleted_at IS NULL;`
- **`user_profiles`**: `user_id UUID PK FK -> users(id)`, `first_name VARCHAR(100) NOT NULL`, `last_name VARCHAR(100) NOT NULL`, `phone VARCHAR(32) NULL`, `avatar_url TEXT NULL`, `job_title VARCHAR(120) NULL`, `department VARCHAR(120) NULL`, `timezone VARCHAR(64) NOT NULL DEFAULT 'UTC'`, `language VARCHAR(16) NOT NULL DEFAULT 'en'`, `updated_at TIMESTAMPTZ NOT NULL`.
- **`user_sessions`**: `id UUID PK`, `user_id UUID NOT NULL FK -> users(id)`, `token_family_id UUID NOT NULL`, `ip_address INET NULL`, `user_agent TEXT NULL`, `last_seen_at TIMESTAMPTZ NOT NULL`, `expires_at TIMESTAMPTZ NOT NULL`, `revoked_at TIMESTAMPTZ NULL`, `created_at TIMESTAMPTZ NOT NULL`.
  - Index: `ix_user_sessions_user_id_active` on `(user_id) WHERE revoked_at IS NULL`.
- **`refresh_tokens`**: `id UUID PK`, `session_id UUID NOT NULL FK -> user_sessions(id)`, `user_id UUID NOT NULL FK -> users(id)`, `token_family_id UUID NOT NULL`, `token_hash VARCHAR(128) NOT NULL UNIQUE`, `expires_at TIMESTAMPTZ NOT NULL`, `revoked_at TIMESTAMPTZ NULL`, `replaced_by_token_id UUID NULL`, `created_at TIMESTAMPTZ NOT NULL`.
- **`verification_tokens`**: `id UUID PK`, `user_id UUID NOT NULL FK -> users(id)`, `purpose VARCHAR(32) NOT NULL` (`EmailVerification`, `PasswordReset`), `token_hash VARCHAR(128) NOT NULL UNIQUE`, `expires_at TIMESTAMPTZ NOT NULL`, `consumed_at TIMESTAMPTZ NULL`, `created_at TIMESTAMPTZ NOT NULL`.
- **`two_factor_secrets`**: `user_id UUID PK FK -> users(id)`, `encrypted_totp_secret TEXT NOT NULL`, `is_enabled BOOLEAN NOT NULL DEFAULT FALSE`, `backup_codes_hashes JSONB NOT NULL DEFAULT '[]'`, `enabled_at TIMESTAMPTZ NULL`, `updated_at TIMESTAMPTZ NOT NULL`.
- **`login_attempts`**: `id UUID PK`, `user_id UUID NULL FK -> users(id)`, `email_attempted VARCHAR(320) NOT NULL`, `ip_address INET NULL`, `succeeded BOOLEAN NOT NULL`, `failure_reason VARCHAR(64) NULL`, `created_at TIMESTAMPTZ NOT NULL`.

### 3.2 Tenancy & Sub-Scope Tables

- **`organizations`** (Tier 3): `id UUID PK`, `name VARCHAR(150) NOT NULL`, `slug VARCHAR(100) NOT NULL`, `status VARCHAR(32) NOT NULL DEFAULT 'Active'` (`Active`, `Suspended`), `settings JSONB NOT NULL DEFAULT '{}'`, `created_by_user_id UUID NOT NULL FK -> users(id)`, `created_at TIMESTAMPTZ NOT NULL`, `updated_at TIMESTAMPTZ NOT NULL`, `deleted_at TIMESTAMPTZ NULL`.
  - Unique partial index: `CREATE UNIQUE INDEX ux_organizations_slug ON organizations (slug) WHERE deleted_at IS NULL;`
- **`tenant_scopes`** (Tier 3): `id UUID PK`, `tenant_id UUID NOT NULL FK -> organizations(id)`, `parent_scope_id UUID NULL FK -> tenant_scopes(id)`, `scope_type VARCHAR(64) NOT NULL`, `name VARCHAR(150) NOT NULL`, `code VARCHAR(64) NOT NULL`, `path TEXT NOT NULL`, `depth INT NOT NULL DEFAULT 0`, `is_archived BOOLEAN NOT NULL DEFAULT FALSE`, `created_at TIMESTAMPTZ NOT NULL`, `updated_at TIMESTAMPTZ NOT NULL`, `deleted_at TIMESTAMPTZ NULL`.
  - Unique partial index: `CREATE UNIQUE INDEX ux_tenant_scopes_tenant_code ON tenant_scopes (tenant_id, code) WHERE deleted_at IS NULL;`
- **`organization_memberships`** (Tier 2: User-Bridge): `id UUID PK`, `tenant_id UUID NOT NULL FK -> organizations(id)`, `user_id UUID NOT NULL FK -> users(id)`, `status VARCHAR(32) NOT NULL DEFAULT 'Active'` (`Active`, `Suspended`), `joined_at TIMESTAMPTZ NOT NULL`, `updated_at TIMESTAMPTZ NOT NULL`, `deleted_at TIMESTAMPTZ NULL`.
  - Unique partial index: `CREATE UNIQUE INDEX ux_org_memberships_tenant_user ON organization_memberships (tenant_id, user_id) WHERE deleted_at IS NULL;`
- **`invitations`** (Tier 3): `id UUID PK`, `tenant_id UUID NOT NULL FK -> organizations(id)`, `email CITEXT NOT NULL`, `normalized_email VARCHAR(320) NOT NULL`, `role_id UUID NOT NULL FK -> roles(id)`, `scope_id UUID NULL FK -> tenant_scopes(id)`, `token_hash VARCHAR(128) NOT NULL UNIQUE`, `status VARCHAR(32) NOT NULL DEFAULT 'Pending'` (`Pending`, `Accepted`, `Rejected`, `Cancelled`, `Expired`), `invited_by_user_id UUID NOT NULL FK -> users(id)`, `expires_at TIMESTAMPTZ NOT NULL`, `accepted_at TIMESTAMPTZ NULL`, `created_at TIMESTAMPTZ NOT NULL`, `updated_at TIMESTAMPTZ NOT NULL`.
  - Unique partial index: `CREATE UNIQUE INDEX ux_invitations_pending_email ON invitations (tenant_id, normalized_email) WHERE status = 'Pending';`
- **`tenant_sequences`** (Tier 3): `tenant_id UUID NOT NULL FK -> organizations(id)`, `sequence_name VARCHAR(64) NOT NULL`, `current_value BIGINT NOT NULL DEFAULT 0`, `updated_at TIMESTAMPTZ NOT NULL`, `PRIMARY KEY (tenant_id, sequence_name)`.

### 3.3 RBAC Tables

- **`permissions`** (Tier 1: Global): `key VARCHAR(128) PK` (`module.action`), `module VARCHAR(64) NOT NULL`, `description TEXT NOT NULL`, `created_at TIMESTAMPTZ NOT NULL`.
- **`roles`** (Tier 3): `id UUID PK`, `tenant_id UUID NOT NULL FK -> organizations(id)`, `name VARCHAR(100) NOT NULL`, `description TEXT NULL`, `is_system_role BOOLEAN NOT NULL DEFAULT FALSE`, `created_at TIMESTAMPTZ NOT NULL`, `updated_at TIMESTAMPTZ NOT NULL`, `deleted_at TIMESTAMPTZ NULL`.
  - Unique partial index: `CREATE UNIQUE INDEX ux_roles_tenant_name ON roles (tenant_id, name) WHERE deleted_at IS NULL;`
- **`role_permissions`** (Tier 3): `tenant_id UUID NOT NULL FK -> organizations(id)`, `role_id UUID NOT NULL FK -> roles(id)`, `permission_key VARCHAR(128) NOT NULL FK -> permissions(key)`, `PRIMARY KEY (role_id, permission_key)`.
- **`membership_roles`** (Tier 3): `id UUID PK`, `tenant_id UUID NOT NULL FK -> organizations(id)`, `membership_id UUID NOT NULL FK -> organization_memberships(id)`, `role_id UUID NOT NULL FK -> roles(id)`, `scope_id UUID NULL FK -> tenant_scopes(id)`, `assigned_by_user_id UUID NOT NULL FK -> users(id)`, `created_at TIMESTAMPTZ NOT NULL`.
  - Unique index: `CREATE UNIQUE INDEX ux_membership_roles_unique ON membership_roles (membership_id, role_id, COALESCE(scope_id, '00000000-0000-0000-0000-000000000000'::uuid));`

### 3.4 Audit & Outbox Tables

- **`audit_logs`** (Tier 3, Monthly Partitioned):
  ```sql
  CREATE TABLE audit_logs (
      id UUID NOT NULL,
      tenant_id UUID NOT NULL,
      actor_user_id UUID NULL,
      scope_id UUID NULL,
      action VARCHAR(128) NOT NULL,
      resource_type VARCHAR(64) NOT NULL,
      resource_id VARCHAR(128) NULL,
      ip_address INET NULL,
      user_agent TEXT NULL,
      metadata JSONB NOT NULL DEFAULT '{}',
      created_at TIMESTAMPTZ NOT NULL,
      PRIMARY KEY (id, created_at)
  ) PARTITION BY RANGE (created_at);
  ```
  - Monthly partitions (`audit_logs_YYYY_MM`) + default partition `audit_logs_default` created via migration/maintenance job.

---

## 4. Explicit PostgreSQL RLS Policy SQL

```sql
-- ============================================================
-- TIER 2: USER-BRIDGE TABLE (organization_memberships)
-- ============================================================
ALTER TABLE organization_memberships ENABLE ROW LEVEL SECURITY;
ALTER TABLE organization_memberships FORCE ROW LEVEL SECURITY;

CREATE POLICY org_memberships_dual_isolation ON organization_memberships
    USING (
        user_id = NULLIF(current_setting('app.current_user_id', true), '')::uuid
        OR tenant_id = NULLIF(current_setting('app.current_tenant_id', true), '')::uuid
        OR current_setting('app.bypass_rls', true) = 'true'
    )
    WITH CHECK (
        tenant_id = NULLIF(current_setting('app.current_tenant_id', true), '')::uuid
        OR current_setting('app.bypass_rls', true) = 'true'
    );

-- ============================================================
-- TIER 3: ORGANIZATIONS (id = app.current_tenant_id)
-- ============================================================
ALTER TABLE organizations ENABLE ROW LEVEL SECURITY;
ALTER TABLE organizations FORCE ROW LEVEL SECURITY;

CREATE POLICY organizations_tenant_isolation ON organizations
    USING (
        id = NULLIF(current_setting('app.current_tenant_id', true), '')::uuid
        OR id IN (
            SELECT om.tenant_id FROM organization_memberships om
            WHERE om.user_id = NULLIF(current_setting('app.current_user_id', true), '')::uuid
              AND om.deleted_at IS NULL
        )
        OR current_setting('app.bypass_rls', true) = 'true'
    )
    WITH CHECK (
        id = NULLIF(current_setting('app.current_tenant_id', true), '')::uuid
        OR current_setting('app.bypass_rls', true) = 'true'
    );

-- ============================================================
-- TIER 3: STRICT TENANT-SCOPED TABLES (tenant_id = app.current_tenant_id)
-- Applied identically to:
--   tenant_scopes, invitations, roles, role_permissions,
--   membership_roles, tenant_sequences, audit_logs
-- ============================================================
DO $$
DECLARE
    tbl TEXT;
BEGIN
    FOREACH tbl IN ARRAY ARRAY[
        'tenant_scopes',
        'invitations',
        'roles',
        'role_permissions',
        'membership_roles',
        'tenant_sequences',
        'audit_logs'
    ]
    LOOP
        EXECUTE format('ALTER TABLE %I ENABLE ROW LEVEL SECURITY;', tbl);
        EXECUTE format('ALTER TABLE %I FORCE ROW LEVEL SECURITY;', tbl);
        EXECUTE format($pol$
            CREATE POLICY tenant_isolation_policy ON %I
                USING (
                    tenant_id = NULLIF(current_setting('app.current_tenant_id', true), '')::uuid
                    OR current_setting('app.bypass_rls', true) = 'true'
                )
                WITH CHECK (
                    tenant_id = NULLIF(current_setting('app.current_tenant_id', true), '')::uuid
                    OR current_setting('app.bypass_rls', true) = 'true'
                );
        $pol$, tbl);
    END LOOP;
END
$$;
```
