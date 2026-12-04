using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace IT.Infra.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class SEP062_DevicePendingSeparation : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "PendingSeparationRecordId",
                table: "UserDevices",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ReturnEvidenceRef",
                table: "UserDevices",
                type: "character varying(256)",
                maxLength: 256,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "PendingSeparationRecordId",
                table: "UserDevices");

            migrationBuilder.DropColumn(
                name: "ReturnEvidenceRef",
                table: "UserDevices");
        }
    }
}
