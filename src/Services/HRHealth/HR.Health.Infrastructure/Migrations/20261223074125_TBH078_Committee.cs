using System;
using HRManagement.ServiceDefaults;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HR.Health.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class TBH078_Committee : Migration
    {
        /// <summary>
        /// PLAN-78 (P-7): every committee report from before this plan becomes approved and is marked «صدر قبل حوكمة اللجنة», with no
        /// committee and no approver invented (its DecidedBy stays empty). Every new column of the reports' table is nullable or has a
        /// database default, so the previous release still writes a report after a rollback. An UPDATE by the migrator matches no row under
        /// forced row security: FORCE is lifted on the table inside the migration's transaction and put back exactly as it was. A second run
        /// changes nothing (a report this plan's pages made has a committee). A test runs this constant on planted rows.
        /// </summary>
        public const string DataStep = """
            DO $$
            DECLARE
                force_reports boolean;
            BEGIN
                SELECT relforcerowsecurity INTO force_reports FROM pg_class WHERE oid = '"MedicalCommitteeReports"'::regclass;
                IF force_reports THEN EXECUTE 'ALTER TABLE "MedicalCommitteeReports" NO FORCE ROW LEVEL SECURITY'; END IF;
                UPDATE "MedicalCommitteeReports"
                SET "Status" = 2,
                    "IssuedBeforeGovernance" = true
                WHERE "CommitteeId" IS NULL
                  AND "IssuedBeforeGovernance" = false
                  AND "Status" = 0;
                IF force_reports THEN EXECUTE 'ALTER TABLE "MedicalCommitteeReports" FORCE ROW LEVEL SECURITY'; END IF;
            END $$;
            """;

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "MedicalCommittees",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    FormedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    FormedByName = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    FormedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    ClosedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    ClosedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MedicalCommittees", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "MedicalCommitteeMembers",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    CommitteeId = table.Column<Guid>(type: "uuid", nullable: false),
                    UserId = table.Column<Guid>(type: "uuid", nullable: false),
                    UserName = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    IsChair = table.Column<bool>(type: "boolean", nullable: false),
                    FirstDay = table.Column<DateOnly>(type: "date", nullable: true),
                    LastDay = table.Column<DateOnly>(type: "date", nullable: true),
                    RequestedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    ConfirmedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    ConfirmedByName = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    ConfirmedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    RemovedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    RemovedByName = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    RemovedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MedicalCommitteeMembers", x => x.Id);
                    table.ForeignKey(
                        name: "FK_MedicalCommitteeMembers_MedicalCommittees_CommitteeId",
                        column: x => x.CommitteeId,
                        principalTable: "MedicalCommittees",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "UX_MedicalCommitteeMembers_OneOpenPerUser",
                table: "MedicalCommitteeMembers",
                columns: new[] { "CommitteeId", "UserId" },
                unique: true,
                filter: "\"RemovedAt\" IS NULL");

            migrationBuilder.AddColumn<Guid>(
                name: "CommitteeId",
                table: "MedicalCommitteeReports",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "CompensationAmount",
                table: "MedicalCommitteeReports",
                type: "numeric(18,2)",
                precision: 18,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "CompensationLegalReference",
                table: "MedicalCommitteeReports",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "DecidedAt",
                table: "MedicalCommitteeReports",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "DecidedBy",
                table: "MedicalCommitteeReports",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "DecidedByName",
                table: "MedicalCommitteeReports",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "DutyFirstDay",
                table: "MedicalCommitteeReports",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "DutyReviewDay",
                table: "MedicalCommitteeReports",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "EffectiveDate",
                table: "MedicalCommitteeReports",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "IssuedBeforeGovernance",
                table: "MedicalCommitteeReports",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<Guid>(
                name: "MakerId",
                table: "MedicalCommitteeReports",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "RejectionReason",
                table: "MedicalCommitteeReports",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "RevisedAt",
                table: "MedicalCommitteeReports",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "RevisedByReportId",
                table: "MedicalCommitteeReports",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "RevisesReportId",
                table: "MedicalCommitteeReports",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "RevisionReason",
                table: "MedicalCommitteeReports",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "SessionClosedAt",
                table: "MedicalCommitteeReports",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "SessionClosedBy",
                table: "MedicalCommitteeReports",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "Status",
                table: "MedicalCommitteeReports",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<uint>(
                name: "xmin",
                table: "MedicalCommitteeReports",
                type: "xid",
                rowVersion: true,
                nullable: false,
                defaultValue: 0u);

            migrationBuilder.AddColumn<Guid>(
                name: "ReportId",
                table: "HealthRetirementRecords",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "WithdrawnAt",
                table: "HealthRetirementRecords",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "WithdrawnByReportId",
                table: "HealthRetirementRecords",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "MedicalCommitteeAttendance",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ReportId = table.Column<Guid>(type: "uuid", nullable: false),
                    MemberId = table.Column<Guid>(type: "uuid", nullable: false),
                    UserId = table.Column<Guid>(type: "uuid", nullable: false),
                    UserName = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    Present = table.Column<bool>(type: "boolean", nullable: false),
                    VotesFor = table.Column<bool>(type: "boolean", nullable: false),
                    RecordedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MedicalCommitteeAttendance", x => x.Id);
                    table.ForeignKey(
                        name: "FK_MedicalCommitteeAttendance_MedicalCommitteeReports_ReportId",
                        column: x => x.ReportId,
                        principalTable: "MedicalCommitteeReports",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_MedicalCommitteeReports_CommitteeId",
                table: "MedicalCommitteeReports",
                column: "CommitteeId");

            migrationBuilder.CreateIndex(
                name: "IX_MedicalCommitteeReports_Status",
                table: "MedicalCommitteeReports",
                column: "Status");

            migrationBuilder.CreateIndex(
                name: "UX_MedicalCommitteeReports_OneOpenRevision",
                table: "MedicalCommitteeReports",
                column: "RevisesReportId",
                unique: true,
                filter: "\"RevisesReportId\" IS NOT NULL AND \"Status\" <> 3");

            migrationBuilder.CreateIndex(
                name: "IX_HealthRetirementRecords_ReportId",
                table: "HealthRetirementRecords",
                column: "ReportId");

            migrationBuilder.CreateIndex(
                name: "IX_MedicalCommitteeAttendance_ReportId_UserId",
                table: "MedicalCommitteeAttendance",
                columns: new[] { "ReportId", "UserId" },
                unique: true);

            // PLAN-78 (P-6, P-7): tenant tables — row security enabled and forced, with the standard policy.
            TenantRlsMigrationHelper.EnableRls(migrationBuilder, "MedicalCommittees");
            TenantRlsMigrationHelper.EnableRls(migrationBuilder, "MedicalCommitteeMembers");
            TenantRlsMigrationHelper.EnableRls(migrationBuilder, "MedicalCommitteeAttendance");

            migrationBuilder.Sql(DataStep);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            TenantRlsMigrationHelper.DisableRls(migrationBuilder, "MedicalCommitteeAttendance");
            TenantRlsMigrationHelper.DisableRls(migrationBuilder, "MedicalCommitteeMembers");
            TenantRlsMigrationHelper.DisableRls(migrationBuilder, "MedicalCommittees");

            migrationBuilder.DropTable(
                name: "MedicalCommitteeMembers");

            migrationBuilder.DropTable(
                name: "MedicalCommittees");

            migrationBuilder.DropTable(
                name: "MedicalCommitteeAttendance");

            migrationBuilder.DropIndex(
                name: "IX_MedicalCommitteeReports_CommitteeId",
                table: "MedicalCommitteeReports");

            migrationBuilder.DropIndex(
                name: "IX_MedicalCommitteeReports_Status",
                table: "MedicalCommitteeReports");

            migrationBuilder.DropIndex(
                name: "UX_MedicalCommitteeReports_OneOpenRevision",
                table: "MedicalCommitteeReports");

            migrationBuilder.DropIndex(
                name: "IX_HealthRetirementRecords_ReportId",
                table: "HealthRetirementRecords");

            migrationBuilder.DropColumn(
                name: "CommitteeId",
                table: "MedicalCommitteeReports");

            migrationBuilder.DropColumn(
                name: "CompensationAmount",
                table: "MedicalCommitteeReports");

            migrationBuilder.DropColumn(
                name: "CompensationLegalReference",
                table: "MedicalCommitteeReports");

            migrationBuilder.DropColumn(
                name: "DecidedAt",
                table: "MedicalCommitteeReports");

            migrationBuilder.DropColumn(
                name: "DecidedBy",
                table: "MedicalCommitteeReports");

            migrationBuilder.DropColumn(
                name: "DecidedByName",
                table: "MedicalCommitteeReports");

            migrationBuilder.DropColumn(
                name: "DutyFirstDay",
                table: "MedicalCommitteeReports");

            migrationBuilder.DropColumn(
                name: "DutyReviewDay",
                table: "MedicalCommitteeReports");

            migrationBuilder.DropColumn(
                name: "EffectiveDate",
                table: "MedicalCommitteeReports");

            migrationBuilder.DropColumn(
                name: "IssuedBeforeGovernance",
                table: "MedicalCommitteeReports");

            migrationBuilder.DropColumn(
                name: "MakerId",
                table: "MedicalCommitteeReports");

            migrationBuilder.DropColumn(
                name: "RejectionReason",
                table: "MedicalCommitteeReports");

            migrationBuilder.DropColumn(
                name: "RevisedAt",
                table: "MedicalCommitteeReports");

            migrationBuilder.DropColumn(
                name: "RevisedByReportId",
                table: "MedicalCommitteeReports");

            migrationBuilder.DropColumn(
                name: "RevisesReportId",
                table: "MedicalCommitteeReports");

            migrationBuilder.DropColumn(
                name: "RevisionReason",
                table: "MedicalCommitteeReports");

            migrationBuilder.DropColumn(
                name: "SessionClosedAt",
                table: "MedicalCommitteeReports");

            migrationBuilder.DropColumn(
                name: "SessionClosedBy",
                table: "MedicalCommitteeReports");

            migrationBuilder.DropColumn(
                name: "Status",
                table: "MedicalCommitteeReports");

            migrationBuilder.DropColumn(
                name: "xmin",
                table: "MedicalCommitteeReports");

            migrationBuilder.DropColumn(
                name: "ReportId",
                table: "HealthRetirementRecords");

            migrationBuilder.DropColumn(
                name: "WithdrawnAt",
                table: "HealthRetirementRecords");

            migrationBuilder.DropColumn(
                name: "WithdrawnByReportId",
                table: "HealthRetirementRecords");
        }
    }
}
