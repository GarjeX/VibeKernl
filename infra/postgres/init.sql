-- Phase 0 PostgreSQL initialization script
-- saas_migrator is the database owner (used exclusively for EF Core migrations).
-- saas_app_user is the restricted runtime role subject to FORCE ROW LEVEL SECURITY.

DO $$
BEGIN
    IF NOT EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'saas_migrator') THEN
        CREATE ROLE saas_migrator LOGIN PASSWORD 'migrator_dev_password';
    END IF;

    IF NOT EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'saas_app_user') THEN
        CREATE ROLE saas_app_user LOGIN PASSWORD 'app_user_dev_password' NOSUPERUSER NOCREATEDB NOCREATEROLE NOINHERIT NOBYPASSRLS;
    END IF;
END
$$;

GRANT CONNECT ON DATABASE saas_platform TO saas_app_user;
GRANT USAGE ON SCHEMA public TO saas_app_user;

ALTER DEFAULT PRIVILEGES FOR ROLE saas_migrator IN SCHEMA public
    GRANT SELECT, INSERT, UPDATE, DELETE ON TABLES TO saas_app_user;

ALTER DEFAULT PRIVILEGES FOR ROLE saas_migrator IN SCHEMA public
    GRANT USAGE, SELECT ON SEQUENCES TO saas_app_user;
