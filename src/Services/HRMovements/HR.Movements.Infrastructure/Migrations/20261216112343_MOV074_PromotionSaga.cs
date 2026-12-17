using System;
using HRManagement.ServiceDefaults;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HR.Movements.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class MOV074_PromotionSaga : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "PayAppliedAt",
                table: "PromotionRequests",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "PayAppliedBase",
                table: "PromotionRequests",
                type: "numeric(18,2)",
                precision: 18,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "PayAppliedBaseBefore",
                table: "PromotionRequests",
                type: "numeric(18,2)",
                precision: 18,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "PayAppliedChangeRequestId",
                table: "PromotionRequests",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "PayAppliedFrom",
                table: "PromotionRequests",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PayAppliedGradeCode",
                table: "PromotionRequests",
                type: "character varying(50)",
                maxLength: 50,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PayAppliedOutcome",
                table: "PromotionRequests",
                type: "character varying(30)",
                maxLength: 30,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "PayAppliedPendingAmount",
                table: "PromotionRequests",
                type: "numeric(18,2)",
                precision: 18,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "PayAppliedPendingFrom",
                table: "PromotionRequests",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "PayAppliedPendingTo",
                table: "PromotionRequests",
                type: "date",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "PromotionSagaStates",
                columns: table => new
                {
                    CorrelationId = table.Column<Guid>(type: "uuid", nullable: false),
                    CurrentState = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    PromotionRequestId = table.Column<Guid>(type: "uuid", nullable: false),
                    EmployeeId = table.Column<Guid>(type: "uuid", nullable: false),
                    ExecutedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    EffectiveDate = table.Column<DateOnly>(type: "date", nullable: false),
                    FromGradeCode = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    ToGradeCode = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    GradeStep = table.Column<int>(type: "integer", nullable: true),
                    SourceLegalRegimeId = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    TransitionDecisionRef = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    HeldPositionId = table.Column<Guid>(type: "uuid", nullable: true),
                    HeldPositionCode = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    ApprovedPayGradeCode = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    ApprovedBaseSalary = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: true),
                    ApprovedPayStartsFrom = table.Column<DateOnly>(type: "date", nullable: true),
                    BusinessCorrelationId = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    PendingParties = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    CompletedParties = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    LastFaultParty = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    LastFaultReason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    TimeoutTokenId = table.Column<Guid>(type: "uuid", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PromotionSagaStates", x => x.CorrelationId);
                });

            migrationBuilder.CreateIndex(
                name: "IX_PromotionSagaStates_TenantId_PromotionRequestId",
                table: "PromotionSagaStates",
                columns: new[] { "TenantId", "PromotionRequestId" });

            // PLAN-74: a tenant table — ENABLE and FORCE row security with the standard policy.
            TenantRlsMigrationHelper.EnableRls(migrationBuilder, "PromotionSagaStates");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "PromotionSagaStates");

            migrationBuilder.DropColumn(
                name: "PayAppliedAt",
                table: "PromotionRequests");

            migrationBuilder.DropColumn(
                name: "PayAppliedBase",
                table: "PromotionRequests");

            migrationBuilder.DropColumn(
                name: "PayAppliedBaseBefore",
                table: "PromotionRequests");

            migrationBuilder.DropColumn(
                name: "PayAppliedChangeRequestId",
                table: "PromotionRequests");

            migrationBuilder.DropColumn(
                name: "PayAppliedFrom",
                table: "PromotionRequests");

            migrationBuilder.DropColumn(
                name: "PayAppliedGradeCode",
                table: "PromotionRequests");

            migrationBuilder.DropColumn(
                name: "PayAppliedOutcome",
                table: "PromotionRequests");

            migrationBuilder.DropColumn(
                name: "PayAppliedPendingAmount",
                table: "PromotionRequests");

            migrationBuilder.DropColumn(
                name: "PayAppliedPendingFrom",
                table: "PromotionRequests");

            migrationBuilder.DropColumn(
                name: "PayAppliedPendingTo",
                table: "PromotionRequests");
        }
    }
}
