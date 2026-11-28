---
name: postgres-rls-efcore
description: Use when designing, migrating, or testing PostgreSQL Row-Level Security (RLS) tables, EF Core TenantSessionInterceptor, and Testcontainers fail-closed isolation tests.
---

# PostgreSQL RLS & EF Core Session Binding SOP

## 1. Classify Every Table Explicitly

Every PostgreSQL table MUST belong to one of three tiers:

1. **Global Platform Tables (`NO RLS`):**
   `users`, `plans`, `permissions`, `integration_providers`, `platform_admins`, `platform_settings`.
2. **User-Bridge Tables (`DUAL POLICY`):**
   `organization_memberships` — allows access when `user_id = NULLIF(current_setting('app.current_user_id', true), '')::uuid` OR `tenant_id = NULLIF(current_setting('app.current_tenant_id', true), '')::uuid`.
3. **Strict Tenant-Scoped Tables (`FORCE ROW LEVEL SECURITY`):**
   All tenant-owned tables (`tenant_scopes`, `invitations`, `roles`, `membership_roles`, `subscriptions`, `usage_records`, `feature_flag_rules`, `integration_connections`, `audit_logs`, `notifications`, `api_keys`, `webhooks`, `files`, `tenant_sequences`).

## 2. Migration SQL Pattern (`FORCE ROW LEVEL SECURITY`)

Run migrations using `saas_migrator` (table owner). Apply RLS in EF Core `migrationBuilder.Sql(...)`:

```sql
ALTER TABLE my_tenant_table ENABLE ROW LEVEL SECURITY;
ALTER TABLE my_tenant_table FORCE ROW LEVEL SECURITY;

CREATE POLICY tenant_isolation_policy ON my_tenant_table
    USING (
        tenant_id = NULLIF(current_setting('app.current_tenant_id', true), '')::uuid
        OR current_setting('app.bypass_rls', true) = 'true'
    )
    WITH CHECK (
        tenant_id = NULLIF(current_setting('app.current_tenant_id', true), '')::uuid
        OR current_setting('app.bypass_rls', true) = 'true'
    );
```

- **Fail-Closed Guarantee:** When `app.current_tenant_id` is unset or empty (`''`), `NULLIF(..., '')::uuid` evaluates to `NULL`, `tenant_id = NULL` is unknown/false, returning **0 rows** on `SELECT` and rejecting `INSERT`/`UPDATE`/`DELETE`.
- **Runtime Role:** Application runtime connects as `saas_app_user` (non-superuser, non-table-owner, no `BYPASSRLS`).

## 3. EF Core `TenantSessionInterceptor`

Bind `SET LOCAL app.current_tenant_id` inside every database transaction opened for a tenant request:

```csharp
public sealed class TenantSessionInterceptor(ITenantContext tenantContext) : DbTransactionInterceptor
{
    public override async Task TransactionStartedAsync(
        DbConnection connection,
        TransactionEndEventData eventData,
        CancellationToken cancellationToken = default)
    {
        if (tenantContext.TenantId is not { } tenantId) return;

        await using var cmd = connection.CreateCommand();
        cmd.Transaction = eventData.Transaction;
        cmd.CommandText = "SELECT set_config('app.current_tenant_id', @tid, true);";
        var param = cmd.CreateParameter();
        param.ParameterName = "tid";
        param.Value = tenantId.ToString();
        cmd.Parameters.Add(param);
        await cmd.ExecuteNonQueryAsync(cancellationToken);
    }
}
```

- Always use `set_config(..., is_local => true)` (`SET LOCAL`) so the setting is scoped strictly to the current transaction and never leaks across pooled connections.

## 4. Fail-Closed Testcontainers Verification

In `SaaS.IntegrationTests`, every new tenant-scoped table MUST have an isolation test that:
1. Seeds Tenant A and Tenant B rows (using `saas_migrator` or `app.bypass_rls = 'true'`).
2. Connects as `saas_app_user` **without** `app.current_tenant_id` set -> asserts `0` rows returned and insert throws `PostgresException` (`42501`).
3. Sets `app.current_tenant_id = TenantA` -> asserts only Tenant A rows are visible and Tenant B rows cannot be updated/deleted.
