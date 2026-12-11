-- PLAN-70 (P-7, AC-34): the catalog fingerprint of one database, read as hrm_backup, before a backup and after its restore; the
-- two must be identical (scripts/ci/acceptance-restore-drill.ps1). Owners, ACLs, row security and FORCE, every policy and its
-- expressions, schemas and functions (SECURITY DEFINER included); on the database named postgres also the roles with their
-- attributes, the memberships (admin, inherit, set) and every database's owner, ACL and settings; per database also the
-- column ACLs and the default privileges. No password, no OID, no row: only what a restore must bring
-- back exactly. An ACL's items are sorted: PostgreSQL keeps no order among them, and a restore may list the same grants
-- in another order. Usage: psql -X -At -v ON_ERROR_STOP=1 -U hrm_backup -d <db> -f ops070-catalog-fingerprint.sql
\set ON_ERROR_STOP on
SELECT current_database() = 'postgres' AS hrm_is_postgres \gset
\if :hrm_is_postgres
SELECT 'role|' || rolname || '|super=' || rolsuper || '|inherit=' || rolinherit || '|createrole=' || rolcreaterole || '|createdb=' || rolcreatedb
       || '|login=' || rolcanlogin || '|replication=' || rolreplication || '|bypassrls=' || rolbypassrls
       || '|connlimit=' || rolconnlimit || '|validuntil=' || coalesce(rolvaliduntil::text, '')
  FROM pg_roles WHERE rolname !~ '^pg_' ORDER BY 1;
SELECT 'member|' || r.rolname || '|' || m.rolname || '|admin=' || a.admin_option || '|inherit=' || a.inherit_option || '|set=' || a.set_option
  FROM pg_auth_members a JOIN pg_roles r ON r.oid = a.member JOIN pg_roles m ON m.oid = a.roleid ORDER BY 1;
SELECT 'database|' || datname || '|owner=' || pg_get_userbyid(datdba) || '|acl=' || coalesce((SELECT string_agg(x::text, ',' ORDER BY x::text) FROM unnest(datacl) x), '')
       || '|connlimit=' || datconnlimit || '|allowconn=' || datallowconn
  FROM pg_database WHERE NOT datistemplate ORDER BY 1;
SELECT 'setting|' || coalesce(pg_get_userbyid(nullif(s.setrole, 0)), '*') || '|' || coalesce(d.datname, '*') || '|' || array_to_string(s.setconfig, ',')
  FROM pg_db_role_setting s LEFT JOIN pg_database d ON d.oid = s.setdatabase ORDER BY 1;
\endif
SELECT 'schema|' || current_database() || '|' || nspname || '|owner=' || pg_get_userbyid(nspowner) || '|acl=' || coalesce((SELECT string_agg(x::text, ',' ORDER BY x::text) FROM unnest(nspacl) x), '')
  FROM pg_namespace WHERE nspname !~ '^pg_' AND nspname <> 'information_schema' ORDER BY 1;
SELECT 'relation|' || current_database() || '|' || n.nspname || '.' || c.relname || '|kind=' || c.relkind::text || '|owner=' || pg_get_userbyid(c.relowner)
       || '|rls=' || c.relrowsecurity || '|force=' || c.relforcerowsecurity || '|acl=' || coalesce((SELECT string_agg(x::text, ',' ORDER BY x::text) FROM unnest(c.relacl) x), '')
  FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace
 WHERE n.nspname !~ '^pg_' AND n.nspname <> 'information_schema' AND c.relkind IN ('r', 'p', 'S', 'v', 'm', 'f')
 ORDER BY 1;
SELECT 'column|' || current_database() || '|' || n.nspname || '.' || c.relname || '.' || a.attname || '|acl=' || (SELECT string_agg(x::text, ',' ORDER BY x::text) FROM unnest(a.attacl) x)
  FROM pg_attribute a JOIN pg_class c ON c.oid = a.attrelid JOIN pg_namespace n ON n.oid = c.relnamespace
 WHERE a.attacl IS NOT NULL AND NOT a.attisdropped AND n.nspname !~ '^pg_' AND n.nspname <> 'information_schema' ORDER BY 1;
SELECT 'defacl|' || current_database() || '|' || pg_get_userbyid(d.defaclrole) || '|' || coalesce(n.nspname, '*') || '|' || d.defaclobjtype::text
       || '|' || (SELECT string_agg(x::text, ',' ORDER BY x::text) FROM unnest(d.defaclacl) x)
  FROM pg_default_acl d LEFT JOIN pg_namespace n ON n.oid = d.defaclnamespace ORDER BY 1;
SELECT 'policy|' || current_database() || '|' || schemaname || '.' || tablename || '|' || policyname || '|' || permissive || '|' || array_to_string(roles, ',')
       || '|' || cmd || '|using=' || coalesce(qual, '') || '|check=' || coalesce(with_check, '')
  FROM pg_policies ORDER BY 1;
SELECT 'function|' || current_database() || '|' || p.oid::regprocedure::text || '|owner=' || pg_get_userbyid(p.proowner) || '|definer=' || p.prosecdef
       || '|acl=' || coalesce((SELECT string_agg(x::text, ',' ORDER BY x::text) FROM unnest(p.proacl) x), '')
  FROM pg_proc p JOIN pg_namespace n ON n.oid = p.pronamespace
 WHERE n.nspname !~ '^pg_' AND n.nspname <> 'information_schema' ORDER BY 1;
