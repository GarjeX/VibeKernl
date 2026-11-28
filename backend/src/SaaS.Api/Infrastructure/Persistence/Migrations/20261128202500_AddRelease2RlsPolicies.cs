using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using SaaS.Api.Infrastructure.Persistence;

#nullable disable

namespace SaaS.Api.Infrastructure.Persistence.Migrations;

[DbContext(typeof(AppDbContext))]
[Migration("20261128202500_AddRelease2RlsPolicies")]
public partial class AddRelease2RlsPolicies : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(
            """
            GRANT SELECT, INSERT, UPDATE, DELETE ON ALL TABLES IN SCHEMA public TO saas_app_user;
            GRANT USAGE, SELECT ON ALL SEQUENCES IN SCHEMA public TO saas_app_user;

            DO $$
            DECLARE
                tbl TEXT;
            BEGIN
                FOREACH tbl IN ARRAY ARRAY[
                    'subscriptions',
                    'invoices',
                    'usage_counters',
                    'usage_records',
                    'feature_flag_rules',
                    'notifications',
                    'notification_preferences',
                    'notification_deliveries'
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
            DO $$
            DECLARE
                tbl TEXT;
            BEGIN
                FOREACH tbl IN ARRAY ARRAY[
                    'subscriptions',
                    'invoices',
                    'usage_counters',
                    'usage_records',
                    'feature_flag_rules',
                    'notifications',
                    'notification_preferences',
                    'notification_deliveries'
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
