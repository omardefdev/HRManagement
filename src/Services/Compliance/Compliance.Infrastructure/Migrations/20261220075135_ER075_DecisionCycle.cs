using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Compliance.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class ER075_DecisionCycle : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateOnly>(
                name: "AppealDeadline",
                table: "DisciplinaryActions",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ApprovalDeciders",
                table: "DisciplinaryActions",
                type: "character varying(400)",
                maxLength: 400,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "DecisionState",
                table: "DisciplinaryActions",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "EffectiveActionType",
                table: "DisciplinaryActions",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "ExpeditedExecution",
                table: "DisciplinaryActions",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "ExpeditedReason",
                table: "DisciplinaryActions",
                type: "character varying(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "FinalAt",
                table: "DisciplinaryActions",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "NotificationFileId",
                table: "DisciplinaryActions",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "NotificationMethod",
                table: "DisciplinaryActions",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "NotificationRecordedAt",
                table: "DisciplinaryActions",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "NotificationRefused",
                table: "DisciplinaryActions",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<Guid>(
                name: "NotifiedBy",
                table: "DisciplinaryActions",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "NotifiedOn",
                table: "DisciplinaryActions",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "RefusalWitnessOne",
                table: "DisciplinaryActions",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "RefusalWitnessTwo",
                table: "DisciplinaryActions",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_DisciplinaryActions_TenantId_DecisionState_AppealDeadline",
                table: "DisciplinaryActions",
                columns: new[] { "TenantId", "DecisionState", "AppealDeadline" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_DisciplinaryActions_TenantId_DecisionState_AppealDeadline",
                table: "DisciplinaryActions");

            migrationBuilder.DropColumn(
                name: "AppealDeadline",
                table: "DisciplinaryActions");

            migrationBuilder.DropColumn(
                name: "ApprovalDeciders",
                table: "DisciplinaryActions");

            migrationBuilder.DropColumn(
                name: "DecisionState",
                table: "DisciplinaryActions");

            migrationBuilder.DropColumn(
                name: "EffectiveActionType",
                table: "DisciplinaryActions");

            migrationBuilder.DropColumn(
                name: "ExpeditedExecution",
                table: "DisciplinaryActions");

            migrationBuilder.DropColumn(
                name: "ExpeditedReason",
                table: "DisciplinaryActions");

            migrationBuilder.DropColumn(
                name: "FinalAt",
                table: "DisciplinaryActions");

            migrationBuilder.DropColumn(
                name: "NotificationFileId",
                table: "DisciplinaryActions");

            migrationBuilder.DropColumn(
                name: "NotificationMethod",
                table: "DisciplinaryActions");

            migrationBuilder.DropColumn(
                name: "NotificationRecordedAt",
                table: "DisciplinaryActions");

            migrationBuilder.DropColumn(
                name: "NotificationRefused",
                table: "DisciplinaryActions");

            migrationBuilder.DropColumn(
                name: "NotifiedBy",
                table: "DisciplinaryActions");

            migrationBuilder.DropColumn(
                name: "NotifiedOn",
                table: "DisciplinaryActions");

            migrationBuilder.DropColumn(
                name: "RefusalWitnessOne",
                table: "DisciplinaryActions");

            migrationBuilder.DropColumn(
                name: "RefusalWitnessTwo",
                table: "DisciplinaryActions");
        }
    }
}
