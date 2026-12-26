using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HR.Training.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class TBH080_CertificateRegister : Migration
    {
        /// <summary>
        /// PLAN-80 (P-8, G-TBH-07): every certificate there is — a completed classroom enrollment (2) with a number, and every row of
        /// LearningCertificates — gets its row in the register and its row in the global index of codes: a new random code made in SQL from
        /// gen_random_uuid() (hexadecimal digits are within Crockford's alphabet; of its 32 digits the version's and the variant's are left
        /// out and sixteen of the random ones taken), another on a collision; the old number kept; a revoked one still revoked; no holder's
        /// name; none revoked by the step. The course's title and code are copied as they are. SQL in the migration's transaction, never
        /// through the context (no audit row); FORCE is lifted on the tables it reads and writes and put back as it was, so it covers every
        /// agency; a second run finds every certificate in the register and changes nothing. A test runs this constant
        /// (Tbh080CertificateRegisterTests).
        /// </summary>
        public const string CertificateRegisterStep = """
            DO $$
            DECLARE
                t text;
                forced text[] := ARRAY[]::text[];
                r record;
                h text;
                new_code text;
            BEGIN
                FOREACH t IN ARRAY ARRAY['TrainingEnrollments', 'TrainingCourses', 'TrainingResults', 'LearningCertificates',
                                         'LearningEnrollments', 'ELearningCourses', 'TrainingCertificates']
                LOOP
                    IF (SELECT relforcerowsecurity FROM pg_class WHERE oid = format('%I', t)::regclass) THEN
                        forced := forced || t;
                        EXECUTE format('ALTER TABLE %I NO FORCE ROW LEVEL SECURITY', t);
                    END IF;
                END LOOP;

                FOR r IN
                    SELECT 0 AS kind, e."Id" AS enrollment, e."TenantId" AS tenant, e."EmployeeId" AS employee, e."CourseId" AS course,
                           left(coalesce(c."TitleAr", ''), 200) AS title, left(c."Code", 100) AS course_code, e."FinalScore" AS score,
                           coalesce(res."GradedAt", e."UpdatedAt") AS issued, left(e."CertificateNo", 100) AS legacy,
                           0 AS status, NULL::timestamptz AS revoked_at
                    FROM "TrainingEnrollments" e
                    JOIN "TrainingCourses" c ON c."Id" = e."CourseId"
                    LEFT JOIN "TrainingResults" res ON res."EnrollmentId" = e."Id"
                    WHERE e."Status" = 2 AND e."CertificateNo" IS NOT NULL
                      AND NOT EXISTS (SELECT 1 FROM "TrainingCertificates" x WHERE x."Kind" = 0 AND x."EnrollmentId" = e."Id")
                    UNION ALL
                    SELECT 1, le."Id", lc."TenantId", le."EmployeeId", le."ELearningCourseId",
                           left(coalesce(ec."TitleAr", ''), 200), left(ec."Code", 100), 100::numeric,
                           lc."IssuedAt", left(lc."CertificateNo", 100),
                           CASE WHEN lc."IsRevoked" THEN 1 ELSE 0 END, lc."RevokedAt"
                    FROM "LearningCertificates" lc
                    JOIN "LearningEnrollments" le ON le."Id" = lc."LearningEnrollmentId"
                    JOIN "ELearningCourses" ec ON ec."Id" = le."ELearningCourseId"
                    WHERE NOT EXISTS (SELECT 1 FROM "TrainingCertificates" x WHERE x."Kind" = 1 AND x."EnrollmentId" = le."Id")
                LOOP
                    LOOP
                        h := replace(gen_random_uuid()::text, '-', '');
                        new_code := upper(substr(h, 1, 12) || substr(h, 14, 3) || substr(h, 18, 1));
                        EXIT WHEN NOT EXISTS (SELECT 1 FROM "TrainingCertificateCodes" WHERE "Code" = new_code);
                    END LOOP;
                    INSERT INTO "TrainingCertificates" ("Id", "TenantId", "CreatedAt", "UpdatedAt", "Code", "Kind", "EnrollmentId", "EmployeeId",
                                                        "CourseId", "CourseTitleAr", "CourseCode", "Score", "HolderMaskedName", "IssuedAt",
                                                        "LegacyNumber", "Status", "RevokedBy", "RevokedAt", "RevocationReason")
                    VALUES (gen_random_uuid(), r.tenant, now(), now(), new_code, r.kind, r.enrollment, r.employee,
                            r.course, r.title, r.course_code, r.score, NULL, r.issued,
                            r.legacy, r.status, NULL, r.revoked_at, NULL);
                    INSERT INTO "TrainingCertificateCodes" ("Code", "AgencyId") VALUES (new_code, r.tenant);
                END LOOP;

                FOREACH t IN ARRAY forced
                LOOP
                    EXECUTE format('ALTER TABLE %I FORCE ROW LEVEL SECURITY', t);
                END LOOP;
            END $$;
            """;

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "PassMark",
                table: "TrainingCourses",
                type: "integer",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "TrainingCertificateCodes",
                columns: table => new
                {
                    Code = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    AgencyId = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TrainingCertificateCodes", x => x.Code);
                });

            migrationBuilder.CreateTable(
                name: "TrainingCertificates",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Code = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Kind = table.Column<int>(type: "integer", nullable: false),
                    EnrollmentId = table.Column<Guid>(type: "uuid", nullable: false),
                    EmployeeId = table.Column<Guid>(type: "uuid", nullable: false),
                    CourseId = table.Column<Guid>(type: "uuid", nullable: false),
                    CourseTitleAr = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    CourseCode = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    Score = table.Column<decimal>(type: "numeric", nullable: true),
                    HolderMaskedName = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    IssuedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    LegacyNumber = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    Status = table.Column<int>(type: "integer", nullable: false),
                    RevokedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    RevokedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    RevocationReason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TrainingCertificates", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_TrainingCertificates_Code",
                table: "TrainingCertificates",
                column: "Code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_TrainingCertificates_EmployeeId",
                table: "TrainingCertificates",
                column: "EmployeeId");

            migrationBuilder.CreateIndex(
                name: "IX_TrainingCertificates_Kind_EnrollmentId",
                table: "TrainingCertificates",
                columns: new[] { "Kind", "EnrollmentId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_TrainingCertificates_LegacyNumber",
                table: "TrainingCertificates",
                column: "LegacyNumber");

            migrationBuilder.Sql(CertificateRegisterStep);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "TrainingCertificateCodes");

            migrationBuilder.DropTable(
                name: "TrainingCertificates");

            migrationBuilder.DropColumn(
                name: "PassMark",
                table: "TrainingCourses");
        }
    }
}
