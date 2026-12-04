using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Auth.Directory.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class SEP062_IdentityLifecycle : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "IdpDisabledAt",
                table: "AuthUsers",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "IdpDisabledBySeparationId",
                table: "AuthUsers",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "IdpProvisionedAt",
                table: "AuthUsers",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "IdpProvisioningError",
                table: "AuthUsers",
                type: "character varying(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "IdpProvisioningStatus",
                table: "AuthUsers",
                type: "character varying(16)",
                maxLength: 16,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "IdpRemovedRolesJson",
                table: "AuthUsers",
                type: "text",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "IdpDisabledAt",
                table: "AuthUsers");

            migrationBuilder.DropColumn(
                name: "IdpDisabledBySeparationId",
                table: "AuthUsers");

            migrationBuilder.DropColumn(
                name: "IdpProvisionedAt",
                table: "AuthUsers");

            migrationBuilder.DropColumn(
                name: "IdpProvisioningError",
                table: "AuthUsers");

            migrationBuilder.DropColumn(
                name: "IdpProvisioningStatus",
                table: "AuthUsers");

            migrationBuilder.DropColumn(
                name: "IdpRemovedRolesJson",
                table: "AuthUsers");
        }
    }
}
