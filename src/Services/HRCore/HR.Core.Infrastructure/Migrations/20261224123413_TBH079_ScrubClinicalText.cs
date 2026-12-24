using HR.Core.Domain.Services;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HR.Core.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class TBH079_ScrubClinicalText : Migration
    {
        /// <summary>One clinical column's scrubbed value: the marker and its source kept, the fixed line after them.</summary>
        private const string ScrubbedReason = $$"""
            CASE
                WHEN "Reason" LIKE 'MedicalRecommendation:%'
                    THEN left("Reason", strpos("Reason", ' — ') - 1) || ' — ' || '{{MedicalEmploymentEffectRules.RecommendationNote}}'
                WHEN substr("Reason", strpos("Reason", ' — ') + 3) IN ('{{MedicalEmploymentEffectRules.CommitteeRetirementNote}}',
                        '{{MedicalEmploymentEffectRules.LimitedDutiesNote}}', '{{MedicalEmploymentEffectRules.DeskWorkNote}}',
                        '{{MedicalEmploymentEffectRules.CompensationNote}}', '{{MedicalEmploymentEffectRules.ReturnToWorkNote}}',
                        '{{MedicalEmploymentEffectRules.OtherDecisionNote}}')
                    THEN "Reason"
                WHEN substr("Reason", strpos("Reason", ' — ') + 3) LIKE '{{MedicalEmploymentEffectRules.CommitteeRetirementNote}}%'
                    THEN left("Reason", strpos("Reason", ' — ') - 1) || ' — ' || '{{MedicalEmploymentEffectRules.CommitteeRetirementNote}}'
                ELSE left("Reason", strpos("Reason", ' — ') - 1) || ' — ' || '{{MedicalEmploymentEffectRules.OtherDecisionNote}}'
            END
            """;

        private const string ScrubbedNotes = $$"""
            CASE
                WHEN "Notes" LIKE 'MedicalRecommendation:%'
                    THEN left("Notes", strpos("Notes", ' — ') - 1) || ' — ' || '{{MedicalEmploymentEffectRules.RecommendationNote}}'
                WHEN substr("Notes", strpos("Notes", ' — ') + 3) IN ('{{MedicalEmploymentEffectRules.CommitteeRetirementNote}}',
                        '{{MedicalEmploymentEffectRules.LimitedDutiesNote}}', '{{MedicalEmploymentEffectRules.DeskWorkNote}}',
                        '{{MedicalEmploymentEffectRules.CompensationNote}}', '{{MedicalEmploymentEffectRules.ReturnToWorkNote}}',
                        '{{MedicalEmploymentEffectRules.OtherDecisionNote}}')
                    THEN "Notes"
                WHEN substr("Notes", strpos("Notes", ' — ') + 3) LIKE '{{MedicalEmploymentEffectRules.CommitteeRetirementNote}}%'
                    THEN left("Notes", strpos("Notes", ' — ') - 1) || ' — ' || '{{MedicalEmploymentEffectRules.CommitteeRetirementNote}}'
                ELSE left("Notes", strpos("Notes", ' — ') - 1) || ' — ' || '{{MedicalEmploymentEffectRules.OtherDecisionNote}}'
            END
            """;

        /// <summary>
        /// PLAN-79 (P-8, D-79-2): before PLAN-78, HR.Core's medical consumers copied a committee's notes and a recommendation's details into
        /// a history row's reason and, for limited duties, an employment record's notes, after their marker
        /// (<c>MedicalDecision:&lt;id&gt;[ Source=…] — &lt;text&gt;</c>, <c>MedicalRecommendation:&lt;id&gt;[ Source=…] — &lt;text&gt;</c>). The marker and its
        /// source stay — the consumers find their row by them — and what follows becomes the fixed line the consumers write today: the
        /// recommendation's line; for a decision, the retirement's line where the old text began with it, the general decision's line
        /// otherwise. A row that already holds one of today's lines, and a row of any other kind, is not touched, so a second run changes
        /// nothing. SQL in the migration's transaction, never an update through the context (no audit row keeps the old text); FORCE is
        /// lifted on the two tables and put back as it was, so it covers every agency. It reports numbers only. A test runs this constant.
        /// </summary>
        public const string DataStep = $$"""
            DO $$
            DECLARE
                force_history boolean;
                force_records boolean;
                histories integer;
                records integer;
            BEGIN
                SELECT relforcerowsecurity INTO force_history FROM pg_class WHERE oid = '"EmploymentStatusHistories"'::regclass;
                SELECT relforcerowsecurity INTO force_records FROM pg_class WHERE oid = '"EmploymentRecords"'::regclass;
                IF force_history THEN EXECUTE 'ALTER TABLE "EmploymentStatusHistories" NO FORCE ROW LEVEL SECURITY'; END IF;
                IF force_records THEN EXECUTE 'ALTER TABLE "EmploymentRecords" NO FORCE ROW LEVEL SECURITY'; END IF;

                UPDATE "EmploymentStatusHistories" t SET "Reason" = s.scrubbed
                FROM (SELECT "Id", {{ScrubbedReason}} AS scrubbed
                      FROM "EmploymentStatusHistories"
                      WHERE ("Reason" LIKE 'MedicalDecision:%' OR "Reason" LIKE 'MedicalRecommendation:%') AND strpos("Reason", ' — ') > 0) s
                WHERE t."Id" = s."Id" AND s.scrubbed IS DISTINCT FROM t."Reason";
                GET DIAGNOSTICS histories = ROW_COUNT;

                UPDATE "EmploymentRecords" t SET "Notes" = s.scrubbed
                FROM (SELECT "Id", {{ScrubbedNotes}} AS scrubbed
                      FROM "EmploymentRecords"
                      WHERE ("Notes" LIKE 'MedicalDecision:%' OR "Notes" LIKE 'MedicalRecommendation:%') AND strpos("Notes", ' — ') > 0) s
                WHERE t."Id" = s."Id" AND s.scrubbed IS DISTINCT FROM t."Notes";
                GET DIAGNOSTICS records = ROW_COUNT;

                IF force_history THEN EXECUTE 'ALTER TABLE "EmploymentStatusHistories" FORCE ROW LEVEL SECURITY'; END IF;
                IF force_records THEN EXECUTE 'ALTER TABLE "EmploymentRecords" FORCE ROW LEVEL SECURITY'; END IF;
                RAISE NOTICE 'TBH079_ScrubClinicalText: % history rows, % employment records', histories, records;
            END $$;
            """;

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(DataStep);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // The scrub is not undone: the replaced text is kept nowhere (D-79-2).
        }
    }
}
