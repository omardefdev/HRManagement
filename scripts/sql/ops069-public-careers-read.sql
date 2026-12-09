-- PLAN-69 (P-7, D-69-2): the public read of /careers under forced row security.
--
-- For each table a public careers page shows, a PERMISSIVE policy FOR SELECT that admits only the rows published to the public
-- (the product's own definition, from the code that lists them: PublicCareersController, CompetitionIntakeService,
-- CompetitionResultsService), and only to a session in the declared public scope (no agency set): an agency's session reads its own
-- rows through tenant_isolation, never another agency's published rows. PostgreSQL ORs it with tenant_isolation for reads only: INSERT, UPDATE and DELETE keep
-- tenant_isolation alone, so no write passes through it. The careers portal's public scope (no agency in the session) reads
-- through it; everything about a candidate runs inside the agency of the portal's session.
--
-- No cycle between the policies: a posting looks at its requisition; a requisition at its competition line; a line, a result
-- version and an org unit at their competition or line; a competition at its own columns only.
--
-- The SQL equals TenantRlsMigrationHelper.PublicCareersReadSql (HR.Core's migration OPS069_PublicCareersRead and the start-up
-- path); Ops069PublicCareersReadSqlTests compares them. hr_core_db only. Idempotent. Run after ten002c-harden-tenant-rls.sql as
-- the role that owns the tables (hr_core_migrator). Exits non-zero (the final DO block) when a listed table lacks the policy or
-- another table carries it.
\set ON_ERROR_STOP on

DO $$
BEGIN
    IF to_regclass('public."RecruitmentCompetitions"') IS NOT NULL
       AND (SELECT pg_catalog.pg_get_userbyid(c.relowner) FROM pg_class c WHERE c.oid = to_regclass('public."RecruitmentCompetitions"')) = current_user THEN
        EXECUTE 'DROP POLICY IF EXISTS careers_public_read ON "RecruitmentCompetitions"';
        EXECUTE $p$CREATE POLICY careers_public_read ON "RecruitmentCompetitions" AS PERMISSIVE FOR SELECT USING (NULLIF(current_setting('app.current_tenant', true), '') IS NULL AND ("AnnouncedAt" IS NOT NULL AND "Status" <> 'Cancelled' AND "PublishingChannel" IN ('PublicOnly', 'Both')))$p$;
    END IF;

    IF to_regclass('public."CompetitionLines"') IS NOT NULL
       AND (SELECT pg_catalog.pg_get_userbyid(c.relowner) FROM pg_class c WHERE c.oid = to_regclass('public."CompetitionLines"')) = current_user THEN
        EXECUTE 'DROP POLICY IF EXISTS careers_public_read ON "CompetitionLines"';
        EXECUTE $p$CREATE POLICY careers_public_read ON "CompetitionLines" AS PERMISSIVE FOR SELECT USING (NULLIF(current_setting('app.current_tenant', true), '') IS NULL AND (EXISTS (SELECT 1 FROM "RecruitmentCompetitions" c WHERE c."Id" = "CompetitionLines"."CompetitionId")))$p$;
    END IF;

    IF to_regclass('public."CompetitionResultVersions"') IS NOT NULL
       AND (SELECT pg_catalog.pg_get_userbyid(c.relowner) FROM pg_class c WHERE c.oid = to_regclass('public."CompetitionResultVersions"')) = current_user THEN
        EXECUTE 'DROP POLICY IF EXISTS careers_public_read ON "CompetitionResultVersions"';
        EXECUTE $p$CREATE POLICY careers_public_read ON "CompetitionResultVersions" AS PERMISSIVE FOR SELECT USING (NULLIF(current_setting('app.current_tenant', true), '') IS NULL AND ("Status" = 'Published' AND EXISTS (SELECT 1 FROM "RecruitmentCompetitions" c WHERE c."Id" = "CompetitionResultVersions"."CompetitionId" AND c."CurrentResultVersionId" = "CompetitionResultVersions"."Id")))$p$;
    END IF;

    IF to_regclass('public."CompetitionResults"') IS NOT NULL
       AND (SELECT pg_catalog.pg_get_userbyid(c.relowner) FROM pg_class c WHERE c.oid = to_regclass('public."CompetitionResults"')) = current_user THEN
        EXECUTE 'DROP POLICY IF EXISTS careers_public_read ON "CompetitionResults"';
        EXECUTE $p$CREATE POLICY careers_public_read ON "CompetitionResults" AS PERMISSIVE FOR SELECT USING (NULLIF(current_setting('app.current_tenant', true), '') IS NULL AND (EXISTS (SELECT 1 FROM "CompetitionResultVersions" v WHERE v."Id" = "CompetitionResults"."ResultVersionId")))$p$;
    END IF;

    IF to_regclass('public."OrgUnits"') IS NOT NULL
       AND (SELECT pg_catalog.pg_get_userbyid(c.relowner) FROM pg_class c WHERE c.oid = to_regclass('public."OrgUnits"')) = current_user THEN
        EXECUTE 'DROP POLICY IF EXISTS careers_public_read ON "OrgUnits"';
        EXECUTE $p$CREATE POLICY careers_public_read ON "OrgUnits" AS PERMISSIVE FOR SELECT USING (NULLIF(current_setting('app.current_tenant', true), '') IS NULL AND (EXISTS (SELECT 1 FROM "CompetitionLines" l WHERE l."OrgUnitId" = "OrgUnits"."Id")))$p$;
    END IF;

    IF to_regclass('public."RecruitmentRequisitions"') IS NOT NULL
       AND (SELECT pg_catalog.pg_get_userbyid(c.relowner) FROM pg_class c WHERE c.oid = to_regclass('public."RecruitmentRequisitions"')) = current_user THEN
        EXECUTE 'DROP POLICY IF EXISTS careers_public_read ON "RecruitmentRequisitions"';
        EXECUTE $p$CREATE POLICY careers_public_read ON "RecruitmentRequisitions" AS PERMISSIVE FOR SELECT USING (NULLIF(current_setting('app.current_tenant', true), '') IS NULL AND ("Status" = 'Published' AND ("PublishingChannel" IN ('PublicOnly', 'Both') OR EXISTS (SELECT 1 FROM "CompetitionLines" l WHERE l."Id" = "RecruitmentRequisitions"."CompetitionLineId"))))$p$;
    END IF;

    IF to_regclass('public."PublicJobPostings"') IS NOT NULL
       AND (SELECT pg_catalog.pg_get_userbyid(c.relowner) FROM pg_class c WHERE c.oid = to_regclass('public."PublicJobPostings"')) = current_user THEN
        EXECUTE 'DROP POLICY IF EXISTS careers_public_read ON "PublicJobPostings"';
        EXECUTE $p$CREATE POLICY careers_public_read ON "PublicJobPostings" AS PERMISSIVE FOR SELECT USING (NULLIF(current_setting('app.current_tenant', true), '') IS NULL AND (("RequisitionId" IS NULL AND ("IsPublished" OR EXISTS (SELECT 1 FROM "RecruitmentCompetitions" c WHERE c."PublicJobPostingId" = "PublicJobPostings"."Id"))) OR ("RequisitionId" IS NOT NULL AND EXISTS (SELECT 1 FROM "RecruitmentRequisitions" r WHERE r."Id" = "PublicJobPostings"."RequisitionId") AND ("IsPublished" OR "ClosingDate" < (now() AT TIME ZONE 'UTC')::date OR EXISTS (SELECT 1 FROM "RecruitmentRequisitions" r WHERE r."Id" = "PublicJobPostings"."RequisitionId" AND r."IntakeClosedAt" IS NOT NULL)))))$p$;
    END IF;

END $$;

DO $$
DECLARE
    problems text;
BEGIN
    SELECT string_agg(problem, ', ' ORDER BY problem) INTO problems FROM (
        SELECT format('%s(missing)', t) AS problem
        FROM unnest(ARRAY['RecruitmentCompetitions', 'CompetitionLines', 'CompetitionResultVersions', 'CompetitionResults', 'OrgUnits', 'RecruitmentRequisitions', 'PublicJobPostings']::text[]) AS t
        WHERE to_regclass(format('public.%I', t)) IS NULL
           OR NOT EXISTS (
               SELECT 1 FROM pg_policy p
               WHERE p.polrelid = to_regclass(format('public.%I', t))
                 AND p.polname = 'careers_public_read'
                 AND p.polcmd = 'r'
                 AND p.polpermissive
                 AND p.polwithcheck IS NULL)
        UNION ALL
        SELECT format('%s(unexpected)', c.relname)
        FROM pg_policy p
        JOIN pg_class c ON c.oid = p.polrelid
        JOIN pg_namespace n ON n.oid = c.relnamespace
        WHERE p.polname = 'careers_public_read'
          AND NOT (n.nspname = 'public' AND c.relname = ANY (ARRAY['RecruitmentCompetitions', 'CompetitionLines', 'CompetitionResultVersions', 'CompetitionResults', 'OrgUnits', 'RecruitmentRequisitions', 'PublicJobPostings']::text[]))
    ) found;
    IF problems IS NOT NULL THEN
        RAISE EXCEPTION 'OPS-069 careers_public_read wrong: %', problems;
    END IF;
    RAISE NOTICE 'OPS-069: careers_public_read verified on % tables.', array_length(ARRAY['RecruitmentCompetitions', 'CompetitionLines', 'CompetitionResultVersions', 'CompetitionResults', 'OrgUnits', 'RecruitmentRequisitions', 'PublicJobPostings']::text[], 1);
END $$;
