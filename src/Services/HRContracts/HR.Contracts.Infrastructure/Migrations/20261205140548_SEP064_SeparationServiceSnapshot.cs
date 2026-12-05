using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HR.Contracts.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class SEP064_SeparationServiceSnapshot : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "LeaveBalanceBasis",
                table: "SeparationSagaStates",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "LeaveDaysBalance",
                table: "SeparationSagaStates",
                type: "numeric",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ServiceInterruptionDays",
                table: "SeparationSagaStates",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "ServiceStartDate",
                table: "SeparationSagaStates",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "LeaveBalanceBasis",
                table: "SeparationRecords",
                type: "character varying(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "LeaveDaysBalance",
                table: "SeparationRecords",
                type: "numeric",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ServiceInterruptionDays",
                table: "SeparationRecords",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ServiceRecordSummary",
                table: "SeparationRecords",
                type: "character varying(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "ServiceStartDate",
                table: "SeparationRecords",
                type: "date",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "LeaveBalanceBasis",
                table: "SeparationSagaStates");

            migrationBuilder.DropColumn(
                name: "LeaveDaysBalance",
                table: "SeparationSagaStates");

            migrationBuilder.DropColumn(
                name: "ServiceInterruptionDays",
                table: "SeparationSagaStates");

            migrationBuilder.DropColumn(
                name: "ServiceStartDate",
                table: "SeparationSagaStates");

            migrationBuilder.DropColumn(
                name: "LeaveBalanceBasis",
                table: "SeparationRecords");

            migrationBuilder.DropColumn(
                name: "LeaveDaysBalance",
                table: "SeparationRecords");

            migrationBuilder.DropColumn(
                name: "ServiceInterruptionDays",
                table: "SeparationRecords");

            migrationBuilder.DropColumn(
                name: "ServiceRecordSummary",
                table: "SeparationRecords");

            migrationBuilder.DropColumn(
                name: "ServiceStartDate",
                table: "SeparationRecords");
        }
    }
}
