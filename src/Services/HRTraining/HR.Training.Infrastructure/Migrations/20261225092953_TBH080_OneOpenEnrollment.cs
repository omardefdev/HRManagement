using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HR.Training.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class TBH080_OneOpenEnrollment : Migration
    {
        /// <summary>
        /// PLAN-80 (P-5, G-TBH-04): before one open enrollment per agency, course and employee is enforced — (1) where an employee holds
        /// several open enrollments (Enrolled 0, Attended 1) in one course, the newest by its enrollment time, then its id, stays and the
        /// others are cancelled (3) with the duplicate's reason; no completed enrollment is touched. (2) Every open enrollment with no first
        /// step gets its four checklist rows (TrainingChecklistDefaults: owner hr-training; 24, 720, 48 and 24 hours; the last not
        /// required), the first marked: its evidence names the approved (1) or executed (4) nomination of that employee and course where
        /// there is one, else the fixed word «before-plan-80»; who marked it stays empty. (3) An open enrollment whose first step exists
        /// but was never marked, or carries no evidence (an older three-save Create that stopped half-way), is marked the same way. SQL in the migration's transaction, never through
        /// the context (no audit row); FORCE is lifted on the three tables and put back as it was, so it covers every agency; a second run
        /// finds nothing to do. A test runs this constant (Tbh080EnrollmentUniquenessTests).
        /// </summary>
        public const string OpenEnrollmentStep = """
            DO $$
            DECLARE
                force_enrollments boolean;
                force_checklists boolean;
                force_nominations boolean;
            BEGIN
                SELECT relforcerowsecurity INTO force_enrollments FROM pg_class WHERE oid = '"TrainingEnrollments"'::regclass;
                SELECT relforcerowsecurity INTO force_checklists FROM pg_class WHERE oid = '"TrainingChecklists"'::regclass;
                SELECT relforcerowsecurity INTO force_nominations FROM pg_class WHERE oid = '"TrainingNominations"'::regclass;
                IF force_enrollments THEN EXECUTE 'ALTER TABLE "TrainingEnrollments" NO FORCE ROW LEVEL SECURITY'; END IF;
                IF force_checklists THEN EXECUTE 'ALTER TABLE "TrainingChecklists" NO FORCE ROW LEVEL SECURITY'; END IF;
                IF force_nominations THEN EXECUTE 'ALTER TABLE "TrainingNominations" NO FORCE ROW LEVEL SECURITY'; END IF;

                UPDATE "TrainingEnrollments" e
                SET "Status" = 3,
                    "CancelledAt" = now(),
                    "CancellationReason" = 'تسجيل مكرر — أُلغي عند فرض تسجيل مفتوح واحد لكل موظف ودورة',
                    "UpdatedAt" = now()
                FROM (
                    SELECT "Id", row_number() OVER (
                        PARTITION BY "TenantId", "CourseId", "EmployeeId"
                        ORDER BY "EnrolledAt" DESC, "Id" DESC) AS rn
                    FROM "TrainingEnrollments"
                    WHERE "Status" IN (0, 1)
                ) d
                WHERE e."Id" = d."Id" AND d.rn > 1;

                INSERT INTO "TrainingChecklists" ("Id", "TenantId", "CreatedAt", "UpdatedAt", "EnrollmentId", "Step", "IsCompleted", "IsRequired",
                                                  "CompletedAt", "CompletedBy", "OwnerRole", "SlaHours", "EvidenceRef", "Notes")
                SELECT gen_random_uuid(), t."TenantId", now(), now(), t."Id", s.step, s.step = 0, s.required,
                       CASE WHEN s.step = 0 THEN now() END, NULL, 'hr-training', s.sla,
                       CASE WHEN s.step = 0 THEN coalesce('nomination:' || t.nomination::text, 'before-plan-80') END, NULL
                FROM (
                    SELECT e."Id", e."TenantId",
                           (SELECT n."Id" FROM "TrainingNominations" n
                            WHERE n."TenantId" = e."TenantId" AND n."EmployeeId" = e."EmployeeId" AND n."CourseId" = e."CourseId"
                              AND n."Status" IN (1, 4)
                            ORDER BY n."NominatedAt" DESC, n."Id" DESC LIMIT 1) AS nomination
                    FROM "TrainingEnrollments" e
                    WHERE e."Status" IN (0, 1)
                      AND NOT EXISTS (SELECT 1 FROM "TrainingChecklists" c WHERE c."EnrollmentId" = e."Id" AND c."Step" = 0)
                ) t
                CROSS JOIN (VALUES (0, 24, true), (1, 720, true), (2, 48, true), (3, 24, false)) AS s(step, sla, required)
                ON CONFLICT ("EnrollmentId", "Step") DO NOTHING;

                UPDATE "TrainingChecklists" c
                SET "IsCompleted" = true,
                    "CompletedAt" = coalesce(c."CompletedAt", now()),
                    "UpdatedAt" = now(),
                    "EvidenceRef" = coalesce('nomination:' || (
                        SELECT n."Id"::text FROM "TrainingNominations" n
                        WHERE n."TenantId" = e."TenantId" AND n."EmployeeId" = e."EmployeeId" AND n."CourseId" = e."CourseId"
                          AND n."Status" IN (1, 4)
                        ORDER BY n."NominatedAt" DESC, n."Id" DESC LIMIT 1), 'before-plan-80')
                FROM "TrainingEnrollments" e
                WHERE c."EnrollmentId" = e."Id" AND c."Step" = 0 AND e."Status" IN (0, 1)
                  AND (NOT c."IsCompleted" OR coalesce(btrim(c."EvidenceRef"), '') = '');

                IF force_enrollments THEN EXECUTE 'ALTER TABLE "TrainingEnrollments" FORCE ROW LEVEL SECURITY'; END IF;
                IF force_checklists THEN EXECUTE 'ALTER TABLE "TrainingChecklists" FORCE ROW LEVEL SECURITY'; END IF;
                IF force_nominations THEN EXECUTE 'ALTER TABLE "TrainingNominations" FORCE ROW LEVEL SECURITY'; END IF;
            END $$;
            """;

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "Basis",
                table: "TrainingEnrollments",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "DirectReason",
                table: "TrainingEnrollments",
                type: "character varying(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "EnrolledBy",
                table: "TrainingEnrollments",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "NominationId",
                table: "TrainingEnrollments",
                type: "uuid",
                nullable: true);

            migrationBuilder.Sql(OpenEnrollmentStep);

            migrationBuilder.CreateIndex(
                name: "IX_TrainingEnrollments_OpenPerEmployeeCourse",
                table: "TrainingEnrollments",
                columns: new[] { "TenantId", "CourseId", "EmployeeId" },
                unique: true,
                filter: "\"Status\" IN (0, 1)");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_TrainingEnrollments_OpenPerEmployeeCourse",
                table: "TrainingEnrollments");

            migrationBuilder.DropColumn(
                name: "Basis",
                table: "TrainingEnrollments");

            migrationBuilder.DropColumn(
                name: "DirectReason",
                table: "TrainingEnrollments");

            migrationBuilder.DropColumn(
                name: "EnrolledBy",
                table: "TrainingEnrollments");

            migrationBuilder.DropColumn(
                name: "NominationId",
                table: "TrainingEnrollments");
        }
    }
}
