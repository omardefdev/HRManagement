using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HR.Contracts.Infrastructure.Migrations
{
    /// <summary>
    /// PLAN-63 (P-4, P-9): the separation that ended a contract (with its status and end date before), the separation that cancelled a pending leave or advance (with the leave's status before and the reason), and the record's post-completion issue. New columns only: no data change.
    /// </summary>
    public partial class SEP063_ContractsCompensationMarkers : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "PostCompletionIssue",
                table: "SeparationRecords",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "CancellationReason",
                table: "LeaveRequests",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "CancelledBySeparationId",
                table: "LeaveRequests",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "StatusBeforeSeparation",
                table: "LeaveRequests",
                type: "character varying(50)",
                maxLength: 50,
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "EndDateBeforeSeparation",
                table: "Contracts",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "StatusBeforeSeparation",
                table: "Contracts",
                type: "character varying(50)",
                maxLength: 50,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "TerminatedBySeparationId",
                table: "Contracts",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "CancellationReason",
                table: "AdvanceRequests",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "CancelledBySeparationId",
                table: "AdvanceRequests",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_LeaveRequests_CancelledBySeparationId",
                table: "LeaveRequests",
                column: "CancelledBySeparationId");

            migrationBuilder.CreateIndex(
                name: "IX_Contracts_TerminatedBySeparationId",
                table: "Contracts",
                column: "TerminatedBySeparationId");

            migrationBuilder.CreateIndex(
                name: "IX_AdvanceRequests_CancelledBySeparationId",
                table: "AdvanceRequests",
                column: "CancelledBySeparationId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_LeaveRequests_CancelledBySeparationId",
                table: "LeaveRequests");

            migrationBuilder.DropIndex(
                name: "IX_Contracts_TerminatedBySeparationId",
                table: "Contracts");

            migrationBuilder.DropIndex(
                name: "IX_AdvanceRequests_CancelledBySeparationId",
                table: "AdvanceRequests");

            migrationBuilder.DropColumn(
                name: "PostCompletionIssue",
                table: "SeparationRecords");

            migrationBuilder.DropColumn(
                name: "CancellationReason",
                table: "LeaveRequests");

            migrationBuilder.DropColumn(
                name: "CancelledBySeparationId",
                table: "LeaveRequests");

            migrationBuilder.DropColumn(
                name: "StatusBeforeSeparation",
                table: "LeaveRequests");

            migrationBuilder.DropColumn(
                name: "EndDateBeforeSeparation",
                table: "Contracts");

            migrationBuilder.DropColumn(
                name: "StatusBeforeSeparation",
                table: "Contracts");

            migrationBuilder.DropColumn(
                name: "TerminatedBySeparationId",
                table: "Contracts");

            migrationBuilder.DropColumn(
                name: "CancellationReason",
                table: "AdvanceRequests");

            migrationBuilder.DropColumn(
                name: "CancelledBySeparationId",
                table: "AdvanceRequests");
        }
    }
}
