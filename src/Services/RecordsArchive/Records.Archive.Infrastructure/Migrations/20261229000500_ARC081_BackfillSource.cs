using Microsoft.EntityFrameworkCore.Migrations;
using Records.Archive.Infrastructure.Services;

#nullable disable

namespace Records.Archive.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class ARC081_BackfillSource : Migration
    {
        /// <summary>
        /// PLAN-81 (P-7, D-81-3): the items archived before get what a new item has. A title in a form a consumer once wrote, in that consumer's
        /// storage location (<see cref="ArchiveLegacyTitles"/>), gives the source's type, its id where the title had it, and the employee; the
        /// class is the kind's, its row made in the agency where it is missing, and a class a person chose stays; the retention is the longer of
        /// the item's own and its class's; the title says what and when, so the raw ids and a complaint's text leave it. Of two items of one
        /// source the oldest takes it, and each other one gets everything else and an index entry that names the first. Nothing is deleted, and
        /// a title in no known form is left as it is. A second run changes nothing: what it did has a source's type and another title. It reports
        /// numbers only. SQL in the migration's transaction; FORCE is lifted on the three tables and put back as it was, so it covers every
        /// agency. A test runs this constant.
        /// </summary>
        public const string DataStep = $$"""
            DO $$
            DECLARE
                force_items boolean;
                force_classes boolean;
                force_entries boolean;
                form record;
                item record;
                parts text[];
                employee uuid;
                source uuid;
                kept text;
                class_id uuid;
                class_years integer;
                filled integer;
                copies integer;
                unknown integer;
            BEGIN
                SELECT relforcerowsecurity INTO force_items FROM pg_class WHERE oid = '"ArchiveItems"'::regclass;
                SELECT relforcerowsecurity INTO force_classes FROM pg_class WHERE oid = '"DocumentClassifications"'::regclass;
                SELECT relforcerowsecurity INTO force_entries FROM pg_class WHERE oid = '"ArchiveIndexEntries"'::regclass;
                IF force_items THEN EXECUTE 'ALTER TABLE "ArchiveItems" NO FORCE ROW LEVEL SECURITY'; END IF;
                IF force_classes THEN EXECUTE 'ALTER TABLE "DocumentClassifications" NO FORCE ROW LEVEL SECURITY'; END IF;
                IF force_entries THEN EXECUTE 'ALTER TABLE "ArchiveIndexEntries" NO FORCE ROW LEVEL SECURITY'; END IF;

                FOR form IN
                    SELECT f.*, c.name_ar, c.name_en, c.years
                    FROM (VALUES
                        ('hire', 'HR.Contracts/Appointments', 'ملف تعيين', 'employee-file',
                         '{{ArchiveLegacyTitles.Hire}}', '{{ArchiveLegacyTitles.HireBare}}'),
                        ('separation', 'HRContracts/Separations', 'ملف إنهاء خدمة', 'employee-file',
                         '{{ArchiveLegacyTitles.Separation}}', '{{ArchiveLegacyTitles.SeparationBare}}'),
                        ('leave-approval', 'HRContracts/LeaveApprovals', 'قرار اعتماد إجازة', 'administrative-decision',
                         '{{ArchiveLegacyTitles.LeaveApproval}}', '{{ArchiveLegacyTitles.LeaveApprovalBare}}'),
                        ('advance-approval', 'HRContracts/AdvanceApprovals', 'قرار اعتماد سلفة', 'administrative-decision',
                         '{{ArchiveLegacyTitles.AdvanceApproval}}', '{{ArchiveLegacyTitles.AdvanceApprovalBare}}'),
                        ('complaint', 'Compliance/Complaints', 'ملف شكوى', 'complaint-grievance',
                         '{{ArchiveLegacyTitles.Complaint}}', '{{ArchiveLegacyTitles.ComplaintBare}}'),
                        ('medical-recommendation', 'HR.Health/Recommendations', 'توصية طبية', 'employee-file',
                         '{{ArchiveLegacyTitles.MedicalRecommendation}}', '{{ArchiveLegacyTitles.MedicalRecommendationBare}}'),
                        ('medical-decision', 'HR.Health/CommitteeReports', 'قرار لجنة طبية', 'employee-file',
                         '{{ArchiveLegacyTitles.MedicalDecision}}', '{{ArchiveLegacyTitles.MedicalDecisionBare}}')
                    ) AS f (kind, place, words, class, form, bare)
                    JOIN (VALUES
                        ('employee-file', 'ملف العامل', 'Employee Personnel File', 75),
                        ('administrative-decision', 'القرار الإداري', 'Administrative Decision', 30),
                        ('complaint-grievance', 'الشكوى والتظلم', 'Complaint and Grievance', 10)
                    ) AS c (code, name_ar, name_en, years) ON c.code = f.class
                LOOP
                    filled := 0;
                    copies := 0;
                    FOR item IN
                        SELECT i."Id", i."TenantId", i."Title", i."ClassificationId"
                        FROM "ArchiveItems" i
                        WHERE i."SourceType" IS NULL AND i."SourceId" IS NULL AND i."StorageLocation" = form.place
                          AND (i."Title" ~ form.form OR i."Title" ~ form.bare)
                        ORDER BY i."CreatedAt", i."Id"
                    LOOP
                        parts := coalesce(regexp_match(item."Title", form.form), regexp_match(item."Title", form.bare));
                        employee := nullif(nullif(parts[1], '')::uuid, '00000000-0000-0000-0000-000000000000'::uuid);
                        source := NULL;
                        IF parts[2] ~ '^({{ArchiveLegacyTitles.Id}}|{{ArchiveLegacyTitles.CompactId}})$' THEN
                            source := nullif(parts[2]::uuid, '00000000-0000-0000-0000-000000000000'::uuid);
                        END IF;

                        kept := NULL;
                        IF source IS NOT NULL THEN
                            SELECT k."ReferenceNumber" INTO kept FROM "ArchiveItems" k
                            WHERE k."TenantId" = item."TenantId" AND k."SourceType" = form.kind AND k."SourceId" = source;
                        END IF;

                        IF item."ClassificationId" IS NOT NULL THEN
                            SELECT d."Id", d."RetentionYears" INTO class_id, class_years FROM "DocumentClassifications" d
                            WHERE d."Id" = item."ClassificationId";
                        ELSE
                            SELECT d."Id", coalesce(d."RetentionYears", form.years) INTO class_id, class_years FROM "DocumentClassifications" d
                            WHERE d."TenantId" = item."TenantId" AND d."Code" = form.class;
                            IF NOT FOUND THEN
                                INSERT INTO "DocumentClassifications"
                                    ("Id", "TenantId", "Code", "NameAr", "NameEn", "RetentionYears", "RetentionCode", "CreatedAt", "UpdatedAt")
                                VALUES (gen_random_uuid(), item."TenantId", form.class, form.name_ar, form.name_en, form.years, form.class, now(), now())
                                RETURNING "Id", "RetentionYears" INTO class_id, class_years;
                            END IF;
                        END IF;

                        UPDATE "ArchiveItems" SET
                            "SourceType" = form.kind,
                            "SourceId" = CASE WHEN kept IS NULL THEN source END,
                            "EmployeeId" = coalesce("EmployeeId", employee),
                            "ClassificationId" = coalesce("ClassificationId", class_id),
                            "RetentionPeriodYears" = greatest("RetentionPeriodYears", class_years),
                            "Title" = form.words || ' — ' || to_char("CreatedAt" AT TIME ZONE 'UTC', 'YYYY-MM-DD')
                        WHERE "Id" = item."Id";
                        filled := filled + 1;

                        IF kept IS NOT NULL THEN
                            -- The first release's references held an employee's id: such a one is not written into an entry.
                            INSERT INTO "ArchiveIndexEntries" ("Id", "TenantId", "ArchiveItemId", "Keywords", "Summary", "CreatedAt", "UpdatedAt")
                            VALUES (gen_random_uuid(), item."TenantId", item."Id", 'مكرر',
                                CASE WHEN kept ~ '{{ArchiveLegacyTitles.Id}}' THEN 'نسخة مكررة من عنصر أقدم' ELSE 'نسخة مكررة من العنصر ' || kept END, now(), now());
                            copies := copies + 1;
                        END IF;
                    END LOOP;

                    SELECT count(*) INTO unknown FROM "ArchiveItems" i WHERE i."SourceType" IS NULL AND i."StorageLocation" = form.place;
                    RAISE NOTICE 'ARC081_BackfillSource: % — % items filled, % of them duplicates, % untouched', form.kind, filled, copies, unknown;
                END LOOP;

                IF force_items THEN EXECUTE 'ALTER TABLE "ArchiveItems" FORCE ROW LEVEL SECURITY'; END IF;
                IF force_classes THEN EXECUTE 'ALTER TABLE "DocumentClassifications" FORCE ROW LEVEL SECURITY'; END IF;
                IF force_entries THEN EXECUTE 'ALTER TABLE "ArchiveIndexEntries" FORCE ROW LEVEL SECURITY'; END IF;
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
            // Not undone: the old titles held ids and texts that are kept nowhere but in the audit log (D-81-3).
        }
    }
}
