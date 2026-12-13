using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HR.Contracts.Infrastructure.Migrations
{
    /// <summary>
    /// PLAN-71 (P-6, P-8, D-71-1, D-71-3): a leave policy says whether its type uses a yearly balance, its longest single request, and its
    /// carry-over at the year's closing. Data, on every existing policy: <c>UsesBalance</c> for <c>Annual</c> alone; <c>MaxDaysPerRequest</c>
    /// the limit the approval applied from code until now (annual 30, sick 15, maternity 90, unpaid 60, other 30), so no approval that
    /// passes today is refused tomorrow; <c>CarryOverMaxDays</c> empty (the closing writes nothing until the catalog decides). The update
    /// runs as the migrator, which an UPDATE under forced row security would make match no row (PLAN-43): FORCE is lifted on the table
    /// inside the migration's transaction and put back exactly as it was.
    /// </summary>
    public partial class LVA071_PolicyLimits : Migration
    {
        public const string Backfill = """
            DO $$
            DECLARE
                force_policies boolean;
            BEGIN
                SELECT relforcerowsecurity INTO force_policies FROM pg_class WHERE oid = '"LeavePolicies"'::regclass;
                IF force_policies THEN EXECUTE 'ALTER TABLE "LeavePolicies" NO FORCE ROW LEVEL SECURITY'; END IF;

                UPDATE "LeavePolicies"
                SET "UsesBalance" = ("LeaveType" = 'Annual'),
                    "MaxDaysPerRequest" = CASE "LeaveType"
                        WHEN 'Annual' THEN 30
                        WHEN 'Sick' THEN 15
                        WHEN 'Maternity' THEN 90
                        WHEN 'Unpaid' THEN 60
                        ELSE 30 END,
                    "CarryOverMaxDays" = NULL;

                IF force_policies THEN EXECUTE 'ALTER TABLE "LeavePolicies" FORCE ROW LEVEL SECURITY'; END IF;
            END $$;
            """;

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "CarryOverMaxDays",
                table: "LeavePolicies",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "MaxDaysPerRequest",
                table: "LeavePolicies",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "UsesBalance",
                table: "LeavePolicies",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.Sql(Backfill);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "CarryOverMaxDays",
                table: "LeavePolicies");

            migrationBuilder.DropColumn(
                name: "MaxDaysPerRequest",
                table: "LeavePolicies");

            migrationBuilder.DropColumn(
                name: "UsesBalance",
                table: "LeavePolicies");
        }
    }
}
