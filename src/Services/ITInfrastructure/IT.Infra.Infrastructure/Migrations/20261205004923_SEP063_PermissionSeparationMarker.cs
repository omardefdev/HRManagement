using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace IT.Infra.Infrastructure.Migrations
{
    /// <summary>
    /// PLAN-63 (P-7): the separation that revoked a system permission, so a cancel restores only those. A new nullable column: no data change.
    /// </summary>
    public partial class SEP063_PermissionSeparationMarker : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "RevokedBySeparationId",
                table: "SystemPermissionRecords",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_SystemPermissionRecords_RevokedBySeparationId",
                table: "SystemPermissionRecords",
                column: "RevokedBySeparationId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_SystemPermissionRecords_RevokedBySeparationId",
                table: "SystemPermissionRecords");

            migrationBuilder.DropColumn(
                name: "RevokedBySeparationId",
                table: "SystemPermissionRecords");
        }
    }
}
