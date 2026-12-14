using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HR.Movements.Infrastructure.Migrations
{
    /// <summary>
    /// PLAN-72 (P-5): the database's last word on open movements, under the guard's lock. One transfer per agency and
    /// employee approved, not executed and not cancelled (a partial unique index), and for each temporary kind (secondment,
    /// loan, delegation) no two periods of one employee that overlap among the approved and active rows that are not cancelled
    /// (an exclusion constraint on the period [StartDate, EndDate]). An overlap between two different kinds has no table to hold
    /// a constraint: the lock and the guard are its proof. No data step: P0 counted no row that breaks them, on the lab's seed
    /// and on the demo. The constraints need btree_gist (uuid with =); the administrator's bootstrap creates it before the
    /// migrations (the migrator has no CREATE on the database), and IF NOT EXISTS lets a stack that migrates as the
    /// administrator create it here.
    /// </summary>
    public partial class MOV072_OneOpenTransfer : Migration
    {
        private static readonly string[] Temporary = ["SecondmentRequests", "LoanAssignmentRequests", "DelegationRequests"];

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateIndex(
                name: "UX_TransferRequests_OneOpenPerEmployee",
                table: "TransferRequests",
                columns: new[] { "TenantId", "EmployeeId" },
                unique: true,
                filter: "\"Status\" = 1 AND NOT \"IsCancelled\"");

            migrationBuilder.Sql("CREATE EXTENSION IF NOT EXISTS btree_gist;");
            foreach (var table in Temporary)
            {
                migrationBuilder.Sql(
                    $"""
                    ALTER TABLE "{table}" ADD CONSTRAINT "EX_{table}_OpenPeriodPerEmployee"
                        EXCLUDE USING gist ("TenantId" WITH =, "EmployeeId" WITH =, daterange("StartDate", "EndDate", '[]') WITH &&)
                        WHERE ("Status" IN (1, 2) AND NOT "IsCancelled");
                    """);
            }
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            foreach (var table in Temporary)
                migrationBuilder.Sql($"""ALTER TABLE "{table}" DROP CONSTRAINT IF EXISTS "EX_{table}_OpenPeriodPerEmployee";""");

            migrationBuilder.DropIndex(
                name: "UX_TransferRequests_OneOpenPerEmployee",
                table: "TransferRequests");
        }
    }
}
