using Microsoft.EntityFrameworkCore.Migrations;
using Records.Archive.Infrastructure.Consumers;

#nullable disable

namespace Records.Archive.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class TBH079_ScrubClinicalText : Migration
    {
        /// <summary>
        /// The two titles' shape: the prefix and its code (no space in it), the employee's id, then the message's old text, then the closing
        /// reference in brackets. The text between the id and the reference is what the scrub removes.
        /// </summary>
        private const string Shape = $$"""^({{MedicalArchiveTitles.DecisionPrefix}}\S+ للموظف [0-9a-fA-F-]{36}|{{MedicalArchiveTitles.RecommendationPrefix}}\S+ للموظف [0-9a-fA-F-]{36})(.*)( \[[^\[\]]*\])$""";

        /// <summary>
        /// PLAN-79 (P-8, D-79-2): the titles of the archive's medical items held the message's text between the employee's id and the
        /// closing reference (<c>ملف طبي — قرار لجنة &lt;code&gt; للموظف &lt;id&gt;: &lt;text&gt; [&lt;ref&gt;]</c>, and its like for a recommendation).
        /// That text is removed, so each title equals what the consumer writes today for the same event (MedicalArchiveTitles) and a
        /// redelivery still finds it. Items of any other kind are not touched, and a second run changes nothing. SQL in the migration's
        /// transaction, never an update through the context (no audit row keeps the old text); FORCE is lifted on the table and put back as
        /// it was, so it covers every agency. It reports a number only. A test runs this constant.
        /// </summary>
        public const string DataStep = $$"""
            DO $$
            DECLARE
                force_items boolean;
                items integer;
            BEGIN
                SELECT relforcerowsecurity INTO force_items FROM pg_class WHERE oid = '"ArchiveItems"'::regclass;
                IF force_items THEN EXECUTE 'ALTER TABLE "ArchiveItems" NO FORCE ROW LEVEL SECURITY'; END IF;
                UPDATE "ArchiveItems"
                SET "Title" = regexp_replace("Title", '{{Shape}}', '\1\3')
                WHERE ("Title" LIKE '{{MedicalArchiveTitles.DecisionPrefix}}%' OR "Title" LIKE '{{MedicalArchiveTitles.RecommendationPrefix}}%')
                  AND "Title" ~ '{{Shape}}'
                  AND regexp_replace("Title", '{{Shape}}', '\1\3') <> "Title";
                GET DIAGNOSTICS items = ROW_COUNT;
                IF force_items THEN EXECUTE 'ALTER TABLE "ArchiveItems" FORCE ROW LEVEL SECURITY'; END IF;
                RAISE NOTICE 'TBH079_ScrubClinicalText: % archive titles', items;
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
