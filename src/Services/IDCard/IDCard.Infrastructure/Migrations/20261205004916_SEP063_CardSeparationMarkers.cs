using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace IDCard.Infrastructure.Migrations
{
    /// <summary>
    /// PLAN-63 (P-7): the separation that revoked a card and what the card was before it (status, revocation time, urgent flag), so a cancel gives back exactly that on its own cards. New nullable columns only: no data change.
    /// </summary>
    public partial class SEP063_CardSeparationMarkers : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "RevokedAtBeforeSeparation",
                table: "IssuedCards",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "RevokedBySeparationId",
                table: "IssuedCards",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "StatusBeforeSeparation",
                table: "IssuedCards",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "UrgentRevokeBeforeSeparation",
                table: "IssuedCards",
                type: "boolean",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_IssuedCards_RevokedBySeparationId",
                table: "IssuedCards",
                column: "RevokedBySeparationId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_IssuedCards_RevokedBySeparationId",
                table: "IssuedCards");

            migrationBuilder.DropColumn(
                name: "RevokedAtBeforeSeparation",
                table: "IssuedCards");

            migrationBuilder.DropColumn(
                name: "RevokedBySeparationId",
                table: "IssuedCards");

            migrationBuilder.DropColumn(
                name: "StatusBeforeSeparation",
                table: "IssuedCards");

            migrationBuilder.DropColumn(
                name: "UrgentRevokeBeforeSeparation",
                table: "IssuedCards");
        }
    }
}
