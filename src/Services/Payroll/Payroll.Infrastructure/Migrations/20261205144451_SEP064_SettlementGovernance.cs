using System;
using HRManagement.ServiceDefaults;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Payroll.Infrastructure.Migrations
{
    /// <summary>
    /// PLAN-64: the end-of-service rules of a framework version; the settlement's governance (its people, revision, holds, payee, inputs'
    /// snapshot and fingerprint, legacy mark, xmin) and its explained lines; the receivable; the clearance Payroll heard per separation; the
    /// deduction a settlement took; a final settlement's batch and order (no run, no line). Data: <see cref="Sep064SettlementGovernanceData"/>.
    /// </summary>
    public partial class SEP064_SettlementGovernance : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<Guid>(
                name: "SalaryLineId",
                table: "PaymentOrders",
                type: "uuid",
                nullable: true,
                oldClrType: typeof(Guid),
                oldType: "uuid");

            migrationBuilder.AlterColumn<Guid>(
                name: "PayrollRunId",
                table: "PaymentOrders",
                type: "uuid",
                nullable: true,
                oldClrType: typeof(Guid),
                oldType: "uuid");

            migrationBuilder.AddColumn<Guid>(
                name: "EndOfServiceSettlementId",
                table: "PaymentOrders",
                type: "uuid",
                nullable: true);

            migrationBuilder.AlterColumn<Guid>(
                name: "PayrollRunId",
                table: "PaymentBatches",
                type: "uuid",
                nullable: true,
                oldClrType: typeof(Guid),
                oldType: "uuid");

            migrationBuilder.AddColumn<Guid>(
                name: "EndOfServiceSettlementId",
                table: "PaymentBatches",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "ApprovedAt",
                table: "EndOfServiceSettlements",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "BankAccountId",
                table: "EndOfServiceSettlements",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "CalculatedBy",
                table: "EndOfServiceSettlements",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ClearanceStatus",
                table: "EndOfServiceSettlements",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<Guid>(
                name: "CreatedBy",
                table: "EndOfServiceSettlements",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "EffectiveDate",
                table: "EndOfServiceSettlements",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "EosRuleId",
                table: "EndOfServiceSettlements",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "FrameworkVersionId",
                table: "EndOfServiceSettlements",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "HoldReason",
                table: "EndOfServiceSettlements",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "InputsHash",
                table: "EndOfServiceSettlements",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "InputsJson",
                table: "EndOfServiceSettlements",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "IsLegacy",
                table: "EndOfServiceSettlements",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<decimal>(
                name: "NetPayable",
                table: "EndOfServiceSettlements",
                type: "numeric(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<DateTime>(
                name: "PaidAt",
                table: "EndOfServiceSettlements",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "PayeeKind",
                table: "EndOfServiceSettlements",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<Guid>(
                name: "PaymentBatchId",
                table: "EndOfServiceSettlements",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "PaymentRequestedAt",
                table: "EndOfServiceSettlements",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "PaymentRequestedBy",
                table: "EndOfServiceSettlements",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PaymentReturnReason",
                table: "EndOfServiceSettlements",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PayrollRegimeCode",
                table: "EndOfServiceSettlements",
                type: "character varying(50)",
                maxLength: 50,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "RecalculatedAt",
                table: "EndOfServiceSettlements",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "RecalculatedBy",
                table: "EndOfServiceSettlements",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "RecalculationReason",
                table: "EndOfServiceSettlements",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "ReceivableAmount",
                table: "EndOfServiceSettlements",
                type: "numeric(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<int>(
                name: "Revision",
                table: "EndOfServiceSettlements",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "SeparationType",
                table: "EndOfServiceSettlements",
                type: "character varying(50)",
                maxLength: 50,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ServiceRegimeCode",
                table: "EndOfServiceSettlements",
                type: "character varying(50)",
                maxLength: 50,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "StatusBeforeHold",
                table: "EndOfServiceSettlements",
                type: "character varying(50)",
                maxLength: 50,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "UpdatedBy",
                table: "EndOfServiceSettlements",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<uint>(
                name: "xmin",
                table: "EndOfServiceSettlements",
                type: "xid",
                rowVersion: true,
                nullable: false,
                defaultValue: 0u);

            migrationBuilder.AddColumn<Guid>(
                name: "SettledBySettlementId",
                table: "DeductionRecords",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "EmployeeReceivables",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    EmployeeId = table.Column<Guid>(type: "uuid", nullable: false),
                    EndOfServiceSettlementId = table.Column<Guid>(type: "uuid", nullable: false),
                    Revision = table.Column<int>(type: "integer", nullable: false),
                    Amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    Reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    Status = table.Column<int>(type: "integer", nullable: false),
                    CancelledAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    CancellationReason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    UpdatedBy = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_EmployeeReceivables", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "EndOfServiceSettlementLines",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    EndOfServiceSettlementId = table.Column<Guid>(type: "uuid", nullable: false),
                    Revision = table.Column<int>(type: "integer", nullable: false),
                    Kind = table.Column<int>(type: "integer", nullable: false),
                    Basis = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    Quantity = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    Rate = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    Amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    ExplanationAr = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                    LegalSourceId = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: true),
                    SourceReference = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    SortOrder = table.Column<int>(type: "integer", nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_EndOfServiceSettlementLines", x => x.Id);
                    table.ForeignKey(
                        name: "FK_EndOfServiceSettlementLines_EndOfServiceSettlements_EndOfSe~",
                        column: x => x.EndOfServiceSettlementId,
                        principalTable: "EndOfServiceSettlements",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "EosRules",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    PayrollConfigurationId = table.Column<Guid>(type: "uuid", nullable: false),
                    RegimeCode = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    SeparationTypeCode = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    GratuityMode = table.Column<int>(type: "integer", nullable: false),
                    GratuityTiersJson = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                    GratuityBase = table.Column<int>(type: "integer", nullable: false),
                    LeavePayout = table.Column<bool>(type: "boolean", nullable: false),
                    LeavePayoutMaxDays = table.Column<int>(type: "integer", nullable: true),
                    LeaveDailyDivisor = table.Column<int>(type: "integer", nullable: false),
                    FinalPay = table.Column<bool>(type: "boolean", nullable: false),
                    TaxTreatment = table.Column<int>(type: "integer", nullable: false),
                    PayeeKind = table.Column<int>(type: "integer", nullable: false),
                    LegalSourceId = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: true),
                    Article = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    LegalStatus = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    InterimExceptionId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    SortOrder = table.Column<int>(type: "integer", nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_EosRules", x => x.Id);
                    table.ForeignKey(
                        name: "FK_EosRules_PayrollConfigurations_PayrollConfigurationId",
                        column: x => x.PayrollConfigurationId,
                        principalTable: "PayrollConfigurations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "SeparationClearanceStates",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    SeparationRecordId = table.Column<Guid>(type: "uuid", nullable: false),
                    EmployeeId = table.Column<Guid>(type: "uuid", nullable: false),
                    Status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    OpenItems = table.Column<int>(type: "integer", nullable: false),
                    ChangedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SeparationClearanceStates", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_PaymentOrders_EndOfServiceSettlementId",
                table: "PaymentOrders",
                column: "EndOfServiceSettlementId");

            migrationBuilder.CreateIndex(
                name: "IX_PaymentBatches_Settlement_BankRef",
                table: "PaymentBatches",
                columns: new[] { "EndOfServiceSettlementId", "BankTransferReference" },
                unique: true,
                filter: "\"EndOfServiceSettlementId\" IS NOT NULL AND \"BankTransferReference\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_DeductionRecords_SettledBySettlementId",
                table: "DeductionRecords",
                column: "SettledBySettlementId",
                filter: "\"SettledBySettlementId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_EmployeeReceivables_EmployeeId",
                table: "EmployeeReceivables",
                column: "EmployeeId");

            migrationBuilder.CreateIndex(
                name: "IX_EmployeeReceivables_EndOfServiceSettlementId",
                table: "EmployeeReceivables",
                column: "EndOfServiceSettlementId");

            migrationBuilder.CreateIndex(
                name: "IX_EndOfServiceSettlementLines_Settlement_Revision",
                table: "EndOfServiceSettlementLines",
                columns: new[] { "EndOfServiceSettlementId", "Revision", "SortOrder" });

            migrationBuilder.CreateIndex(
                name: "IX_EosRules_Version_Regime_Type",
                table: "EosRules",
                columns: new[] { "PayrollConfigurationId", "RegimeCode", "SeparationTypeCode" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_SeparationClearanceStates_Tenant_Separation",
                table: "SeparationClearanceStates",
                columns: new[] { "TenantId", "SeparationRecordId" },
                unique: true);

            if (migrationBuilder.ActiveProvider == "Npgsql.EntityFrameworkCore.PostgreSQL")
            {
                // PLAN-64: the data step (the legacy versions' interim rules, the legacy settlements, the older final recoveries), FORCE
                // lifted per table and put back; then the four new tables are tenant tables with forced row security, as PAY058's.
                migrationBuilder.Sql(Sep064SettlementGovernanceData.Up());
                TenantRlsMigrationHelper.EnableRls(migrationBuilder,
                    "EosRules", "EndOfServiceSettlementLines", "EmployeeReceivables", "SeparationClearanceStates");
            }
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "EmployeeReceivables");

            migrationBuilder.DropTable(
                name: "EndOfServiceSettlementLines");

            migrationBuilder.DropTable(
                name: "EosRules");

            migrationBuilder.DropTable(
                name: "SeparationClearanceStates");

            migrationBuilder.DropIndex(
                name: "IX_PaymentOrders_EndOfServiceSettlementId",
                table: "PaymentOrders");

            migrationBuilder.DropIndex(
                name: "IX_PaymentBatches_Settlement_BankRef",
                table: "PaymentBatches");

            migrationBuilder.DropIndex(
                name: "IX_DeductionRecords_SettledBySettlementId",
                table: "DeductionRecords");

            migrationBuilder.DropColumn(
                name: "EndOfServiceSettlementId",
                table: "PaymentOrders");

            migrationBuilder.DropColumn(
                name: "EndOfServiceSettlementId",
                table: "PaymentBatches");

            migrationBuilder.DropColumn(
                name: "ApprovedAt",
                table: "EndOfServiceSettlements");

            migrationBuilder.DropColumn(
                name: "BankAccountId",
                table: "EndOfServiceSettlements");

            migrationBuilder.DropColumn(
                name: "CalculatedBy",
                table: "EndOfServiceSettlements");

            migrationBuilder.DropColumn(
                name: "ClearanceStatus",
                table: "EndOfServiceSettlements");

            migrationBuilder.DropColumn(
                name: "CreatedBy",
                table: "EndOfServiceSettlements");

            migrationBuilder.DropColumn(
                name: "EffectiveDate",
                table: "EndOfServiceSettlements");

            migrationBuilder.DropColumn(
                name: "EosRuleId",
                table: "EndOfServiceSettlements");

            migrationBuilder.DropColumn(
                name: "FrameworkVersionId",
                table: "EndOfServiceSettlements");

            migrationBuilder.DropColumn(
                name: "HoldReason",
                table: "EndOfServiceSettlements");

            migrationBuilder.DropColumn(
                name: "InputsHash",
                table: "EndOfServiceSettlements");

            migrationBuilder.DropColumn(
                name: "InputsJson",
                table: "EndOfServiceSettlements");

            migrationBuilder.DropColumn(
                name: "IsLegacy",
                table: "EndOfServiceSettlements");

            migrationBuilder.DropColumn(
                name: "NetPayable",
                table: "EndOfServiceSettlements");

            migrationBuilder.DropColumn(
                name: "PaidAt",
                table: "EndOfServiceSettlements");

            migrationBuilder.DropColumn(
                name: "PayeeKind",
                table: "EndOfServiceSettlements");

            migrationBuilder.DropColumn(
                name: "PaymentBatchId",
                table: "EndOfServiceSettlements");

            migrationBuilder.DropColumn(
                name: "PaymentRequestedAt",
                table: "EndOfServiceSettlements");

            migrationBuilder.DropColumn(
                name: "PaymentRequestedBy",
                table: "EndOfServiceSettlements");

            migrationBuilder.DropColumn(
                name: "PaymentReturnReason",
                table: "EndOfServiceSettlements");

            migrationBuilder.DropColumn(
                name: "PayrollRegimeCode",
                table: "EndOfServiceSettlements");

            migrationBuilder.DropColumn(
                name: "RecalculatedAt",
                table: "EndOfServiceSettlements");

            migrationBuilder.DropColumn(
                name: "RecalculatedBy",
                table: "EndOfServiceSettlements");

            migrationBuilder.DropColumn(
                name: "RecalculationReason",
                table: "EndOfServiceSettlements");

            migrationBuilder.DropColumn(
                name: "ReceivableAmount",
                table: "EndOfServiceSettlements");

            migrationBuilder.DropColumn(
                name: "Revision",
                table: "EndOfServiceSettlements");

            migrationBuilder.DropColumn(
                name: "SeparationType",
                table: "EndOfServiceSettlements");

            migrationBuilder.DropColumn(
                name: "ServiceRegimeCode",
                table: "EndOfServiceSettlements");

            migrationBuilder.DropColumn(
                name: "StatusBeforeHold",
                table: "EndOfServiceSettlements");

            migrationBuilder.DropColumn(
                name: "UpdatedBy",
                table: "EndOfServiceSettlements");

            migrationBuilder.DropColumn(
                name: "xmin",
                table: "EndOfServiceSettlements");

            migrationBuilder.DropColumn(
                name: "SettledBySettlementId",
                table: "DeductionRecords");

            migrationBuilder.AlterColumn<Guid>(
                name: "SalaryLineId",
                table: "PaymentOrders",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"),
                oldClrType: typeof(Guid),
                oldType: "uuid",
                oldNullable: true);

            migrationBuilder.AlterColumn<Guid>(
                name: "PayrollRunId",
                table: "PaymentOrders",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"),
                oldClrType: typeof(Guid),
                oldType: "uuid",
                oldNullable: true);

            migrationBuilder.AlterColumn<Guid>(
                name: "PayrollRunId",
                table: "PaymentBatches",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"),
                oldClrType: typeof(Guid),
                oldType: "uuid",
                oldNullable: true);
        }
    }
}
