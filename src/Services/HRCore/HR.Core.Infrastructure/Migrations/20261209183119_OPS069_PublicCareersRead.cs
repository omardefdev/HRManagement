using HRManagement.ServiceDefaults;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HR.Core.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class OPS069_PublicCareersRead : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // PLAN-69 (P-7, D-69-2): the careers portal's public read under forced row security — a PERMISSIVE SELECT policy per table
            // /careers shows, admitting only the rows published to the public (TenantRlsMigrationHelper.PublicCareersReadPolicies).
            // No write passes through it. On tables this role owns (the migrator on a server); the bootstrap applies the same SQL
            // (scripts/sql/ops069-public-careers-read.sql) on every deploy and checks it.
            migrationBuilder.Sql(TenantRlsMigrationHelper.PublicCareersReadSql);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            foreach (var (table, _) in TenantRlsMigrationHelper.PublicCareersReadPolicies)
                migrationBuilder.Sql($"DROP POLICY IF EXISTS {TenantRlsMigrationHelper.PublicCareersReadPolicyName} ON \"{table}\";");
        }
    }
}
