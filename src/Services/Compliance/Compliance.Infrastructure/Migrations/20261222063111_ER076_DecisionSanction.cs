using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Compliance.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class ER076_DecisionSanction : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "SubstituteSanctionTypeId",
                table: "DisciplinaryAppeals",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "CatalogVersionId",
                table: "DisciplinaryActions",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "EffectFrom",
                table: "DisciplinaryActions",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "EffectSnapshotJson",
                table: "DisciplinaryActions",
                type: "character varying(4000)",
                maxLength: 4000,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "EffectiveSnapshotJson",
                table: "DisciplinaryActions",
                type: "character varying(4000)",
                maxLength: 4000,
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "ErasureDueOn",
                table: "DisciplinaryActions",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "SanctionTypeId",
                table: "DisciplinaryActions",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_DisciplinaryActions_TenantId_SanctionTypeId",
                table: "DisciplinaryActions",
                columns: new[] { "TenantId", "SanctionTypeId" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_DisciplinaryActions_TenantId_SanctionTypeId",
                table: "DisciplinaryActions");

            migrationBuilder.DropColumn(
                name: "SubstituteSanctionTypeId",
                table: "DisciplinaryAppeals");

            migrationBuilder.DropColumn(
                name: "CatalogVersionId",
                table: "DisciplinaryActions");

            migrationBuilder.DropColumn(
                name: "EffectFrom",
                table: "DisciplinaryActions");

            migrationBuilder.DropColumn(
                name: "EffectSnapshotJson",
                table: "DisciplinaryActions");

            migrationBuilder.DropColumn(
                name: "EffectiveSnapshotJson",
                table: "DisciplinaryActions");

            migrationBuilder.DropColumn(
                name: "ErasureDueOn",
                table: "DisciplinaryActions");

            migrationBuilder.DropColumn(
                name: "SanctionTypeId",
                table: "DisciplinaryActions");
        }
    }
}
