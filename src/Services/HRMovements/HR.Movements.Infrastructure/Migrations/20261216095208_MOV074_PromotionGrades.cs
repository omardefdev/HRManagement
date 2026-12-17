using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HR.Movements.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class MOV074_PromotionGrades : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "CancelledBy",
                table: "PromotionRequests",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ExecutionAttempt",
                table: "PromotionRequests",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<Guid>(
                name: "ExecutionId",
                table: "PromotionRequests",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "ExecutionRequestedAt",
                table: "PromotionRequests",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "FromGradeCode",
                table: "PromotionRequests",
                type: "character varying(50)",
                maxLength: 50,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "FromGradeNameAr",
                table: "PromotionRequests",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "HeldPositionCode",
                table: "PromotionRequests",
                type: "character varying(50)",
                maxLength: 50,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "HeldPositionId",
                table: "PromotionRequests",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "HoldRefusal",
                table: "PromotionRequests",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "HoldState",
                table: "PromotionRequests",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<DateTime>(
                name: "HoldUpdatedAt",
                table: "PromotionRequests",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "PayEstimateCurrentBase",
                table: "PromotionRequests",
                type: "numeric(18,2)",
                precision: 18,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PayEstimateCurrentGradeCode",
                table: "PromotionRequests",
                type: "character varying(50)",
                maxLength: 50,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "PayEstimateDifference",
                table: "PromotionRequests",
                type: "numeric(18,2)",
                precision: 18,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "PayEstimateNewBase",
                table: "PromotionRequests",
                type: "numeric(18,2)",
                precision: 18,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PayEstimateNewGradeCode",
                table: "PromotionRequests",
                type: "character varying(50)",
                maxLength: 50,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "PayEstimatePendingAmount",
                table: "PromotionRequests",
                type: "numeric(18,2)",
                precision: 18,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "PayEstimateSkipsSettledMonth",
                table: "PromotionRequests",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<DateOnly>(
                name: "PayEstimateStartsFrom",
                table: "PromotionRequests",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "PayEstimatedAt",
                table: "PromotionRequests",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "RejectedAt",
                table: "PromotionRequests",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "RejectedBy",
                table: "PromotionRequests",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "RejectionReason",
                table: "PromotionRequests",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ToGradeCode",
                table: "PromotionRequests",
                type: "character varying(50)",
                maxLength: 50,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ToGradeNameAr",
                table: "PromotionRequests",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "CancelledBy",
                table: "DelegationRequests",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "RejectedAt",
                table: "DelegationRequests",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "RejectedBy",
                table: "DelegationRequests",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "RejectionReason",
                table: "DelegationRequests",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_PromotionRequests_TenantId_ExecutionId",
                table: "PromotionRequests",
                columns: new[] { "TenantId", "ExecutionId" },
                unique: true,
                filter: "\"ExecutionId\" IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_PromotionRequests_TenantId_ExecutionId",
                table: "PromotionRequests");

            migrationBuilder.DropColumn(
                name: "CancelledBy",
                table: "PromotionRequests");

            migrationBuilder.DropColumn(
                name: "ExecutionAttempt",
                table: "PromotionRequests");

            migrationBuilder.DropColumn(
                name: "ExecutionId",
                table: "PromotionRequests");

            migrationBuilder.DropColumn(
                name: "ExecutionRequestedAt",
                table: "PromotionRequests");

            migrationBuilder.DropColumn(
                name: "FromGradeCode",
                table: "PromotionRequests");

            migrationBuilder.DropColumn(
                name: "FromGradeNameAr",
                table: "PromotionRequests");

            migrationBuilder.DropColumn(
                name: "HeldPositionCode",
                table: "PromotionRequests");

            migrationBuilder.DropColumn(
                name: "HeldPositionId",
                table: "PromotionRequests");

            migrationBuilder.DropColumn(
                name: "HoldRefusal",
                table: "PromotionRequests");

            migrationBuilder.DropColumn(
                name: "HoldState",
                table: "PromotionRequests");

            migrationBuilder.DropColumn(
                name: "HoldUpdatedAt",
                table: "PromotionRequests");

            migrationBuilder.DropColumn(
                name: "PayEstimateCurrentBase",
                table: "PromotionRequests");

            migrationBuilder.DropColumn(
                name: "PayEstimateCurrentGradeCode",
                table: "PromotionRequests");

            migrationBuilder.DropColumn(
                name: "PayEstimateDifference",
                table: "PromotionRequests");

            migrationBuilder.DropColumn(
                name: "PayEstimateNewBase",
                table: "PromotionRequests");

            migrationBuilder.DropColumn(
                name: "PayEstimateNewGradeCode",
                table: "PromotionRequests");

            migrationBuilder.DropColumn(
                name: "PayEstimatePendingAmount",
                table: "PromotionRequests");

            migrationBuilder.DropColumn(
                name: "PayEstimateSkipsSettledMonth",
                table: "PromotionRequests");

            migrationBuilder.DropColumn(
                name: "PayEstimateStartsFrom",
                table: "PromotionRequests");

            migrationBuilder.DropColumn(
                name: "PayEstimatedAt",
                table: "PromotionRequests");

            migrationBuilder.DropColumn(
                name: "RejectedAt",
                table: "PromotionRequests");

            migrationBuilder.DropColumn(
                name: "RejectedBy",
                table: "PromotionRequests");

            migrationBuilder.DropColumn(
                name: "RejectionReason",
                table: "PromotionRequests");

            migrationBuilder.DropColumn(
                name: "ToGradeCode",
                table: "PromotionRequests");

            migrationBuilder.DropColumn(
                name: "ToGradeNameAr",
                table: "PromotionRequests");

            migrationBuilder.DropColumn(
                name: "CancelledBy",
                table: "DelegationRequests");

            migrationBuilder.DropColumn(
                name: "RejectedAt",
                table: "DelegationRequests");

            migrationBuilder.DropColumn(
                name: "RejectedBy",
                table: "DelegationRequests");

            migrationBuilder.DropColumn(
                name: "RejectionReason",
                table: "DelegationRequests");
        }
    }
}
