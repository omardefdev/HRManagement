using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HR.Contracts.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class TBH079_ScrubClinicalText : Migration
    {
        /// <summary>PLAN-79 (P-8): the reason a separation from HR.Health holds after the scrub.</summary>
        public const string MedicalSeparationReason = "قرار اللجنة الطبية — المرجع في سجل الفصل";

        /// <summary>
        /// PLAN-79 (P-8, D-79-2): before PLAN-78, a medical committee's notes became the reason of the separation HR.Contracts opened. The
        /// reason of every separation whose source is HR.Health becomes «قرار اللجنة الطبية — المرجع في سجل الفصل» wherever it holds a text,
        /// whatever the text — a Draft's own reason is HR's to write again. Separations of any other source are not touched, and a second run
        /// changes nothing. SQL in the migration's transaction, never an update through the context (no audit row keeps the old text); FORCE
        /// is lifted on the table and put back as it was, so it covers every agency. It reports a number only. A test runs this constant.
        /// </summary>
        public const string DataStep = $$"""
            DO $$
            DECLARE
                force_separations boolean;
                separations integer;
            BEGIN
                SELECT relforcerowsecurity INTO force_separations FROM pg_class WHERE oid = '"SeparationRecords"'::regclass;
                IF force_separations THEN EXECUTE 'ALTER TABLE "SeparationRecords" NO FORCE ROW LEVEL SECURITY'; END IF;
                UPDATE "SeparationRecords"
                SET "Reason" = '{{MedicalSeparationReason}}'
                WHERE "SourceKind" = 'Health'
                  AND "Reason" IS NOT NULL AND btrim("Reason") <> ''
                  AND "Reason" <> '{{MedicalSeparationReason}}';
                GET DIAGNOSTICS separations = ROW_COUNT;
                IF force_separations THEN EXECUTE 'ALTER TABLE "SeparationRecords" FORCE ROW LEVEL SECURITY'; END IF;
                RAISE NOTICE 'TBH079_ScrubClinicalText: % separation reasons', separations;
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
