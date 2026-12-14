-- PLAN-72 (P-5): the extensions a database's migrations need and its migrator may not create. A trusted extension needs
-- CREATE on the database, which only the administrator holds; the migrator owns the tables and creates the constraints.
-- Idempotent. Run as the administrator, connected to hr_movements_db, before the migrations (bootstrap.sh step 3,
-- docker/init-service-roles.sh on a first initialisation).
--   btree_gist: the exclusion constraints of migration MOV072 compare uuid with = inside a GiST index (one open period per
--   employee for secondments, loans and delegations).
CREATE EXTENSION IF NOT EXISTS btree_gist;
