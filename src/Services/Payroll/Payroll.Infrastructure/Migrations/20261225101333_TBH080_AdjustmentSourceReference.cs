using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Payroll.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class TBH080_AdjustmentSourceReference : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "SourceReference",
                table: "PayrollAdjustments",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_PayrollAdjustments_Tenant_SourceReference",
                table: "PayrollAdjustments",
                columns: new[] { "TenantId", "SourceReference" },
                unique: true,
                filter: "\"SourceReference\" IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_PayrollAdjustments_Tenant_SourceReference",
                table: "PayrollAdjustments");

            migrationBuilder.DropColumn(
                name: "SourceReference",
                table: "PayrollAdjustments");
        }
    }
}
