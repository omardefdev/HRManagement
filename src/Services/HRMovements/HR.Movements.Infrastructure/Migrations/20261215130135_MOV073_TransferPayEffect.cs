using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HR.Movements.Infrastructure.Migrations
{
    /// <summary>
    /// PLAN-73 (P-5, P-8, P-9): the transfer's target grade and the estimate stored with its approval; the financial impact as a read model
    /// of what Payroll applied (the rows entered by hand before this plan keep their values and get <c>Origin</c> 0, «entered by hand»); the
    /// saga's decision date, target grade and approved estimate, and the secondment's start date. No data step changes an existing row.
    /// </summary>
    public partial class MOV073_TransferPayEffect : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "ApprovedBaseSalary",
                table: "TransferSagaStates",
                type: "numeric(18,2)",
                precision: 18,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ApprovedPayGradeCode",
                table: "TransferSagaStates",
                type: "character varying(50)",
                maxLength: 50,
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "ApprovedPayStartsFrom",
                table: "TransferSagaStates",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "EffectiveDate",
                table: "TransferSagaStates",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "TargetPayGradeCode",
                table: "TransferSagaStates",
                type: "character varying(50)",
                maxLength: 50,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "PayEstimateCurrentBase",
                table: "TransferRequests",
                type: "numeric(18,2)",
                precision: 18,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PayEstimateCurrentGradeCode",
                table: "TransferRequests",
                type: "character varying(50)",
                maxLength: 50,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "PayEstimateDifference",
                table: "TransferRequests",
                type: "numeric(18,2)",
                precision: 18,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "PayEstimateNewBase",
                table: "TransferRequests",
                type: "numeric(18,2)",
                precision: 18,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PayEstimateNewGradeCode",
                table: "TransferRequests",
                type: "character varying(50)",
                maxLength: 50,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "PayEstimatePendingAmount",
                table: "TransferRequests",
                type: "numeric(18,2)",
                precision: 18,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "PayEstimateSkipsSettledMonth",
                table: "TransferRequests",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<DateOnly>(
                name: "PayEstimateStartsFrom",
                table: "TransferRequests",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "PayEstimatedAt",
                table: "TransferRequests",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "TargetPayGradeCode",
                table: "TransferRequests",
                type: "character varying(50)",
                maxLength: 50,
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "AppliedFrom",
                table: "TransferFinancialImpacts",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "ChangeRequestId",
                table: "TransferFinancialImpacts",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "NewBaseSalary",
                table: "TransferFinancialImpacts",
                type: "numeric(18,2)",
                precision: 18,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "NewGradeCode",
                table: "TransferFinancialImpacts",
                type: "character varying(50)",
                maxLength: 50,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "NoChangeReason",
                table: "TransferFinancialImpacts",
                type: "character varying(300)",
                maxLength: 300,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "Origin",
                table: "TransferFinancialImpacts",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "PayrollOutcome",
                table: "TransferFinancialImpacts",
                type: "character varying(30)",
                maxLength: 30,
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "PendingFrom",
                table: "TransferFinancialImpacts",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "PendingRetroAmount",
                table: "TransferFinancialImpacts",
                type: "numeric(18,2)",
                precision: 18,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "PendingTo",
                table: "TransferFinancialImpacts",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "PreviousBaseSalary",
                table: "TransferFinancialImpacts",
                type: "numeric(18,2)",
                precision: 18,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PreviousGradeCode",
                table: "TransferFinancialImpacts",
                type: "character varying(50)",
                maxLength: 50,
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "StartDate",
                table: "SecondmentSagaStates",
                type: "date",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_TransferFinancialImpacts_OnePayrollRowPerRequest",
                table: "TransferFinancialImpacts",
                columns: new[] { "TenantId", "TransferRequestId" },
                unique: true,
                filter: "\"Origin\" = 1");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_TransferFinancialImpacts_OnePayrollRowPerRequest",
                table: "TransferFinancialImpacts");

            migrationBuilder.DropColumn(
                name: "ApprovedBaseSalary",
                table: "TransferSagaStates");

            migrationBuilder.DropColumn(
                name: "ApprovedPayGradeCode",
                table: "TransferSagaStates");

            migrationBuilder.DropColumn(
                name: "ApprovedPayStartsFrom",
                table: "TransferSagaStates");

            migrationBuilder.DropColumn(
                name: "EffectiveDate",
                table: "TransferSagaStates");

            migrationBuilder.DropColumn(
                name: "TargetPayGradeCode",
                table: "TransferSagaStates");

            migrationBuilder.DropColumn(
                name: "PayEstimateCurrentBase",
                table: "TransferRequests");

            migrationBuilder.DropColumn(
                name: "PayEstimateCurrentGradeCode",
                table: "TransferRequests");

            migrationBuilder.DropColumn(
                name: "PayEstimateDifference",
                table: "TransferRequests");

            migrationBuilder.DropColumn(
                name: "PayEstimateNewBase",
                table: "TransferRequests");

            migrationBuilder.DropColumn(
                name: "PayEstimateNewGradeCode",
                table: "TransferRequests");

            migrationBuilder.DropColumn(
                name: "PayEstimatePendingAmount",
                table: "TransferRequests");

            migrationBuilder.DropColumn(
                name: "PayEstimateSkipsSettledMonth",
                table: "TransferRequests");

            migrationBuilder.DropColumn(
                name: "PayEstimateStartsFrom",
                table: "TransferRequests");

            migrationBuilder.DropColumn(
                name: "PayEstimatedAt",
                table: "TransferRequests");

            migrationBuilder.DropColumn(
                name: "TargetPayGradeCode",
                table: "TransferRequests");

            migrationBuilder.DropColumn(
                name: "AppliedFrom",
                table: "TransferFinancialImpacts");

            migrationBuilder.DropColumn(
                name: "ChangeRequestId",
                table: "TransferFinancialImpacts");

            migrationBuilder.DropColumn(
                name: "NewBaseSalary",
                table: "TransferFinancialImpacts");

            migrationBuilder.DropColumn(
                name: "NewGradeCode",
                table: "TransferFinancialImpacts");

            migrationBuilder.DropColumn(
                name: "NoChangeReason",
                table: "TransferFinancialImpacts");

            migrationBuilder.DropColumn(
                name: "Origin",
                table: "TransferFinancialImpacts");

            migrationBuilder.DropColumn(
                name: "PayrollOutcome",
                table: "TransferFinancialImpacts");

            migrationBuilder.DropColumn(
                name: "PendingFrom",
                table: "TransferFinancialImpacts");

            migrationBuilder.DropColumn(
                name: "PendingRetroAmount",
                table: "TransferFinancialImpacts");

            migrationBuilder.DropColumn(
                name: "PendingTo",
                table: "TransferFinancialImpacts");

            migrationBuilder.DropColumn(
                name: "PreviousBaseSalary",
                table: "TransferFinancialImpacts");

            migrationBuilder.DropColumn(
                name: "PreviousGradeCode",
                table: "TransferFinancialImpacts");

            migrationBuilder.DropColumn(
                name: "StartDate",
                table: "SecondmentSagaStates");
        }
    }
}
