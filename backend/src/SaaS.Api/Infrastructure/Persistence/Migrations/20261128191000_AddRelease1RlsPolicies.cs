using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using SaaS.Api.Infrastructure.Persistence;

#nullable disable

namespace SaaS.Api.Infrastructure.Persistence.Migrations;

[DbContext(typeof(AppDbContext))]
[Migration("20261128191000_AddRelease1RlsPolicies")]
public partial class AddRelease1RlsPolicies : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(
            """
            -- Ensure saas_app_user role exists and has table privileges
            DO $$
            BEGIN
                IF NOT EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'saas_app_user') THEN
                    CREATE ROLE saas_app_user LOGIN PASSWORD 'app_user_dev_password' NOSUPERUSER NOCREATEDB NOCREATEROLE NOINHERIT NOBYPASSRLS;
                END IF;
            END
            $$;

            GRANT USAGE ON SCHEMA public TO saas_app_user;
            GRANT SELECT, INSERT, UPDATE, DELETE ON ALL TABLES IN SCHEMA public TO saas_app_user;
            GRANT USAGE, SELECT ON ALL SEQUENCES IN SCHEMA public TO saas_app_user;

            -- Tier 2: User-Bridge Table (organization_memberships)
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

            -- Tier 3: Organizations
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

            -- Tier 3: Strict Tenant-Scoped Tables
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
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(
            """
            DROP POLICY IF EXISTS org_memberships_dual_isolation ON organization_memberships;
            ALTER TABLE organization_memberships DISABLE ROW LEVEL SECURITY;

            DROP POLICY IF EXISTS organizations_tenant_isolation ON organizations;
            ALTER TABLE organizations DISABLE ROW LEVEL SECURITY;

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
                    EXECUTE format('DROP POLICY IF EXISTS tenant_isolation_policy ON %I;', tbl);
                    EXECUTE format('ALTER TABLE %I DISABLE ROW LEVEL SECURITY;', tbl);
                END LOOP;
            END
            $$;
            """);
    }
}
