using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Payroll.Infrastructure.Migrations
{
    /// <summary>
    /// PLAN-63 (P-7): the separation that closed a pay profile, so a cancel reactivates that profile only. A new nullable column: no data change (a profile closed before this release has none, and its separation is compensated by hand).
    /// </summary>
    public partial class SEP063_PayProfileSeparationMarker : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "DeactivatedBySeparationId",
                table: "EmployeePayProfiles",
                type: "uuid",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "DeactivatedBySeparationId",
                table: "EmployeePayProfiles");
        }
    }
}
