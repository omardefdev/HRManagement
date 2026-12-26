using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HR.Training.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class TBH080_MissionDecision : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "DecidedAt",
                table: "MissionFiles",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "DecidedBy",
                table: "MissionFiles",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "DecisionDate",
                table: "MissionFiles",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "DecisionNumber",
                table: "MissionFiles",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "RejectionReason",
                table: "MissionFiles",
                type: "character varying(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "ReviewedAt",
                table: "MissionFiles",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "ReviewedBy",
                table: "MissionFiles",
                type: "uuid",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "DecidedAt",
                table: "MissionFiles");

            migrationBuilder.DropColumn(
                name: "DecidedBy",
                table: "MissionFiles");

            migrationBuilder.DropColumn(
                name: "DecisionDate",
                table: "MissionFiles");

            migrationBuilder.DropColumn(
                name: "DecisionNumber",
                table: "MissionFiles");

            migrationBuilder.DropColumn(
                name: "RejectionReason",
                table: "MissionFiles");

            migrationBuilder.DropColumn(
                name: "ReviewedAt",
                table: "MissionFiles");

            migrationBuilder.DropColumn(
                name: "ReviewedBy",
                table: "MissionFiles");
        }
    }
}
