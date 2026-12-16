using System;
using HRManagement.ServiceDefaults;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HR.Core.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class MOV074_PositionHolds : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "PromotionPositionHolds",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    PromotionRequestId = table.Column<Guid>(type: "uuid", nullable: false),
                    EmployeeId = table.Column<Guid>(type: "uuid", nullable: false),
                    FundedPositionId = table.Column<Guid>(type: "uuid", nullable: true),
                    PositionCode = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true),
                    State = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    HeldAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    ReleasedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    ReleaseReason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    OccupiedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    VacatedPositionId = table.Column<Guid>(type: "uuid", nullable: true),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PromotionPositionHolds", x => x.Id);
                    table.ForeignKey(
                        name: "FK_PromotionPositionHolds_FundedPositions_FundedPositionId",
                        column: x => x.FundedPositionId,
                        principalTable: "FundedPositions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_PromotionPositionHolds_FundedPositionId",
                table: "PromotionPositionHolds",
                column: "FundedPositionId");

            migrationBuilder.CreateIndex(
                name: "IX_PromotionPositionHolds_TenantId_EmployeeId",
                table: "PromotionPositionHolds",
                columns: new[] { "TenantId", "EmployeeId" });

            migrationBuilder.CreateIndex(
                name: "UX_PromotionPositionHolds_OneHeldPerPosition",
                table: "PromotionPositionHolds",
                columns: new[] { "TenantId", "FundedPositionId" },
                unique: true,
                filter: "\"State\" = 'Held'");

            migrationBuilder.CreateIndex(
                name: "UX_PromotionPositionHolds_OnePerRequest",
                table: "PromotionPositionHolds",
                columns: new[] { "TenantId", "PromotionRequestId" },
                unique: true);

            // PLAN-74 (P-6): a tenant table — ENABLE and FORCE row security with the standard policy.
            TenantRlsMigrationHelper.EnableRls(migrationBuilder, "PromotionPositionHolds");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "PromotionPositionHolds");
        }
    }
}
