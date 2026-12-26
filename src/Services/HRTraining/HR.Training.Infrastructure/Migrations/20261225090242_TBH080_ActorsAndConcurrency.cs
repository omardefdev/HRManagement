using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HR.Training.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class TBH080_ActorsAndConcurrency : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "EditedBy",
                table: "TrainingPlans",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<uint>(
                name: "xmin",
                table: "TrainingPlans",
                type: "xid",
                rowVersion: true,
                nullable: false,
                defaultValue: 0u);

            migrationBuilder.AddColumn<DateTime>(
                name: "DecidedAt",
                table: "TrainingNominations",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "DecidedBy",
                table: "TrainingNominations",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<uint>(
                name: "xmin",
                table: "TrainingNominations",
                type: "xid",
                rowVersion: true,
                nullable: false,
                defaultValue: 0u);

            migrationBuilder.AddColumn<uint>(
                name: "xmin",
                table: "TrainingEnrollments",
                type: "xid",
                rowVersion: true,
                nullable: false,
                defaultValue: 0u);

            migrationBuilder.AddColumn<uint>(
                name: "xmin",
                table: "MissionFiles",
                type: "xid",
                rowVersion: true,
                nullable: false,
                defaultValue: 0u);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "EditedBy",
                table: "TrainingPlans");

            migrationBuilder.DropColumn(
                name: "xmin",
                table: "TrainingPlans");

            migrationBuilder.DropColumn(
                name: "DecidedAt",
                table: "TrainingNominations");

            migrationBuilder.DropColumn(
                name: "DecidedBy",
                table: "TrainingNominations");

            migrationBuilder.DropColumn(
                name: "xmin",
                table: "TrainingNominations");

            migrationBuilder.DropColumn(
                name: "xmin",
                table: "TrainingEnrollments");

            migrationBuilder.DropColumn(
                name: "xmin",
                table: "MissionFiles");
        }
    }
}
