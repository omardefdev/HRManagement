using System;
using HRManagement.ServiceDefaults;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HR.Health.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class TBH078_Consents : Migration
    {
        /// <summary>
        /// PLAN-78 (P-4, G-TBH-01): every medical record whose four old fields were a consent by the old rule's shape — a time and a
        /// purpose — gets one consent row with that time, purpose, expiry and withdrawal exactly as they were, marked carried over with the
        /// reference «ترحيل PLAN-78» and no document. A record with no time or no purpose gets none: no consent is invented. The old
        /// columns are not dropped (the previous release still reads them after a rollback). An INSERT by the migrator matches no row under
        /// forced row security: FORCE is lifted on the two tables the statement reads and writes, inside the migration's transaction, and
        /// put back exactly as it was. A second run adds nothing (the NOT EXISTS, and UX_MedicalConsents_OneCarriedOverPerRecord). A test
        /// runs this constant on planted rows.
        /// </summary>
        public const string DataStep = """
            DO $$
            DECLARE
                force_records boolean;
                force_consents boolean;
            BEGIN
                SELECT relforcerowsecurity INTO force_records FROM pg_class WHERE oid = '"MedicalRecords"'::regclass;
                SELECT relforcerowsecurity INTO force_consents FROM pg_class WHERE oid = '"MedicalConsents"'::regclass;
                IF force_records THEN EXECUTE 'ALTER TABLE "MedicalRecords" NO FORCE ROW LEVEL SECURITY'; END IF;
                IF force_consents THEN EXECUTE 'ALTER TABLE "MedicalConsents" NO FORCE ROW LEVEL SECURITY'; END IF;
                INSERT INTO "MedicalConsents" ("Id", "TenantId", "CreatedAt", "UpdatedAt", "MedicalRecordId", "Purpose", "GivenAt", "ExpiresAt",
                                               "WithdrawnAt", "Origin", "Reference")
                SELECT gen_random_uuid(), r."TenantId", now(), now(), r."Id", left(r."ConsentPurpose", 256), r."ConsentGivenAt",
                       r."ConsentExpiresAt", r."ConsentWithdrawnAt", 1, 'ترحيل PLAN-78'
                FROM "MedicalRecords" r
                WHERE r."ConsentGivenAt" IS NOT NULL
                  AND r."ConsentPurpose" IS NOT NULL
                  AND btrim(r."ConsentPurpose") <> ''
                  AND NOT EXISTS (SELECT 1 FROM "MedicalConsents" c WHERE c."MedicalRecordId" = r."Id" AND c."Origin" = 1);
                IF force_records THEN EXECUTE 'ALTER TABLE "MedicalRecords" FORCE ROW LEVEL SECURITY'; END IF;
                IF force_consents THEN EXECUTE 'ALTER TABLE "MedicalConsents" FORCE ROW LEVEL SECURITY'; END IF;
            END $$;
            """;

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "MedicalConsents",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    MedicalRecordId = table.Column<Guid>(type: "uuid", nullable: false),
                    Purpose = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    GivenAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    ExpiresAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    DocumentFileId = table.Column<Guid>(type: "uuid", nullable: true),
                    Origin = table.Column<int>(type: "integer", nullable: false),
                    Reference = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    RecordedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    RecordedByName = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    WithdrawnAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    WithdrawnBy = table.Column<Guid>(type: "uuid", nullable: true),
                    WithdrawnByName = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    WithdrawalReason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MedicalConsents", x => x.Id);
                    table.ForeignKey(
                        name: "FK_MedicalConsents_MedicalRecords_MedicalRecordId",
                        column: x => x.MedicalRecordId,
                        principalTable: "MedicalRecords",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_MedicalConsents_MedicalRecordId",
                table: "MedicalConsents",
                column: "MedicalRecordId");

            migrationBuilder.CreateIndex(
                name: "UX_MedicalConsents_OneCarriedOverPerRecord",
                table: "MedicalConsents",
                column: "MedicalRecordId",
                unique: true,
                filter: "\"Origin\" = 1");

            migrationBuilder.CreateTable(
                name: "EmergencyOverrides",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    RecommendationId = table.Column<Guid>(type: "uuid", nullable: false),
                    EmployeeId = table.Column<Guid>(type: "uuid", nullable: false),
                    Reason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                    UsedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    UsedByName = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    UsedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    ReviewDueAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    ReviewedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    ReviewedByName = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    ReviewedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    ReviewOutcome = table.Column<int>(type: "integer", nullable: true),
                    ReviewNote = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_EmergencyOverrides", x => x.Id);
                    table.ForeignKey(
                        name: "FK_EmergencyOverrides_MedicalRecommendations_RecommendationId",
                        column: x => x.RecommendationId,
                        principalTable: "MedicalRecommendations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_EmergencyOverrides_RecommendationId",
                table: "EmergencyOverrides",
                column: "RecommendationId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_EmergencyOverrides_ReviewDueAt",
                table: "EmergencyOverrides",
                column: "ReviewDueAt");

            // PLAN-78 (P-4, P-5): tenant tables — row security enabled and forced, with the standard policy.
            TenantRlsMigrationHelper.EnableRls(migrationBuilder, "MedicalConsents");
            TenantRlsMigrationHelper.EnableRls(migrationBuilder, "EmergencyOverrides");

            migrationBuilder.Sql(DataStep);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            TenantRlsMigrationHelper.DisableRls(migrationBuilder, "EmergencyOverrides");
            TenantRlsMigrationHelper.DisableRls(migrationBuilder, "MedicalConsents");

            migrationBuilder.DropTable(
                name: "EmergencyOverrides");

            migrationBuilder.DropTable(
                name: "MedicalConsents");
        }
    }
}
