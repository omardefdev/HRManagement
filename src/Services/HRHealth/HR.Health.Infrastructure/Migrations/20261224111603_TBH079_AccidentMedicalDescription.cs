using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HR.Health.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class TBH079_AccidentMedicalDescription : Migration
    {
        /// <summary>
        /// PLAN-79 (P-4, D-79-1): an accident's old description held what happened and its medical detail in one field, which cannot be
        /// split by a rule; the safe reading is that it is clinical. Every accident with a description gets it whole in the new clinical
        /// column, and its administrative description is left empty (the page says «نُقل الوصف إلى القسم السريري»). Nothing else of it
        /// changes. SQL in the migration's transaction, never an update through the context, so the audit log keeps no copy of the text;
        /// an UPDATE by the migrator matches no row under forced row security, so FORCE is lifted on the table and put back as it was. It
        /// covers every agency and changes nothing on a second run (the administrative description is empty by then). The service
        /// protects the moved values with its key ring at its next start (P-9). A test runs this constant on planted rows.
        /// </summary>
        public const string DataStep = """
            DO $$
            DECLARE
                force_accidents boolean;
            BEGIN
                SELECT relforcerowsecurity INTO force_accidents FROM pg_class WHERE oid = '"WorkplaceAccidents"'::regclass;
                IF force_accidents THEN EXECUTE 'ALTER TABLE "WorkplaceAccidents" NO FORCE ROW LEVEL SECURITY'; END IF;
                UPDATE "WorkplaceAccidents"
                SET "MedicalDescription" = CASE
                        WHEN "MedicalDescription" IS NULL OR btrim("MedicalDescription") = '' THEN "Description"
                        ELSE "MedicalDescription" || E'\n' || "Description"
                    END,
                    "Description" = ''
                WHERE "Description" IS NOT NULL AND btrim("Description") <> '';
                IF force_accidents THEN EXECUTE 'ALTER TABLE "WorkplaceAccidents" FORCE ROW LEVEL SECURITY'; END IF;
            END $$;
            """;

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Nullable: the previous release never reads it, and still writes an accident after a rollback.
            migrationBuilder.AddColumn<string>(
                name: "MedicalDescription",
                table: "WorkplaceAccidents",
                type: "text",
                nullable: true);

            migrationBuilder.Sql(DataStep);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "MedicalDescription",
                table: "WorkplaceAccidents");
        }
    }
}
