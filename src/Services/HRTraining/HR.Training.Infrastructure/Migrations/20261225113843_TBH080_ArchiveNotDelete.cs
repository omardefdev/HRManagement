using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HR.Training.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class TBH080_ArchiveNotDelete : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_CourseModules_ELearningCourses_ELearningCourseId",
                table: "CourseModules");

            migrationBuilder.DropForeignKey(
                name: "FK_LearningCertificates_LearningEnrollments_LearningEnrollment~",
                table: "LearningCertificates");

            migrationBuilder.DropForeignKey(
                name: "FK_LearningEnrollments_ELearningCourses_ELearningCourseId",
                table: "LearningEnrollments");

            migrationBuilder.DropForeignKey(
                name: "FK_Lessons_CourseModules_CourseModuleId",
                table: "Lessons");

            migrationBuilder.DropForeignKey(
                name: "FK_TrainingResults_TrainingEnrollments_EnrollmentId",
                table: "TrainingResults");

            migrationBuilder.AddColumn<DateTime>(
                name: "ArchivedAt",
                table: "TrainingProviders",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "ArchivedBy",
                table: "TrainingProviders",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "ArchivedAt",
                table: "TrainingCourses",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "ArchivedBy",
                table: "TrainingCourses",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "ArchivedAt",
                table: "QualificationCodes",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "ArchivedBy",
                table: "QualificationCodes",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "ArchivedAt",
                table: "ELearningCourses",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "ArchivedBy",
                table: "ELearningCourses",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddForeignKey(
                name: "FK_CourseModules_ELearningCourses_ELearningCourseId",
                table: "CourseModules",
                column: "ELearningCourseId",
                principalTable: "ELearningCourses",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_LearningCertificates_LearningEnrollments_LearningEnrollment~",
                table: "LearningCertificates",
                column: "LearningEnrollmentId",
                principalTable: "LearningEnrollments",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_LearningEnrollments_ELearningCourses_ELearningCourseId",
                table: "LearningEnrollments",
                column: "ELearningCourseId",
                principalTable: "ELearningCourses",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_Lessons_CourseModules_CourseModuleId",
                table: "Lessons",
                column: "CourseModuleId",
                principalTable: "CourseModules",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_TrainingResults_TrainingEnrollments_EnrollmentId",
                table: "TrainingResults",
                column: "EnrollmentId",
                principalTable: "TrainingEnrollments",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_CourseModules_ELearningCourses_ELearningCourseId",
                table: "CourseModules");

            migrationBuilder.DropForeignKey(
                name: "FK_LearningCertificates_LearningEnrollments_LearningEnrollment~",
                table: "LearningCertificates");

            migrationBuilder.DropForeignKey(
                name: "FK_LearningEnrollments_ELearningCourses_ELearningCourseId",
                table: "LearningEnrollments");

            migrationBuilder.DropForeignKey(
                name: "FK_Lessons_CourseModules_CourseModuleId",
                table: "Lessons");

            migrationBuilder.DropForeignKey(
                name: "FK_TrainingResults_TrainingEnrollments_EnrollmentId",
                table: "TrainingResults");

            migrationBuilder.DropColumn(
                name: "ArchivedAt",
                table: "TrainingProviders");

            migrationBuilder.DropColumn(
                name: "ArchivedBy",
                table: "TrainingProviders");

            migrationBuilder.DropColumn(
                name: "ArchivedAt",
                table: "TrainingCourses");

            migrationBuilder.DropColumn(
                name: "ArchivedBy",
                table: "TrainingCourses");

            migrationBuilder.DropColumn(
                name: "ArchivedAt",
                table: "QualificationCodes");

            migrationBuilder.DropColumn(
                name: "ArchivedBy",
                table: "QualificationCodes");

            migrationBuilder.DropColumn(
                name: "ArchivedAt",
                table: "ELearningCourses");

            migrationBuilder.DropColumn(
                name: "ArchivedBy",
                table: "ELearningCourses");

            migrationBuilder.AddForeignKey(
                name: "FK_CourseModules_ELearningCourses_ELearningCourseId",
                table: "CourseModules",
                column: "ELearningCourseId",
                principalTable: "ELearningCourses",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_LearningCertificates_LearningEnrollments_LearningEnrollment~",
                table: "LearningCertificates",
                column: "LearningEnrollmentId",
                principalTable: "LearningEnrollments",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_LearningEnrollments_ELearningCourses_ELearningCourseId",
                table: "LearningEnrollments",
                column: "ELearningCourseId",
                principalTable: "ELearningCourses",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_Lessons_CourseModules_CourseModuleId",
                table: "Lessons",
                column: "CourseModuleId",
                principalTable: "CourseModules",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_TrainingResults_TrainingEnrollments_EnrollmentId",
                table: "TrainingResults",
                column: "EnrollmentId",
                principalTable: "TrainingEnrollments",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);
        }
    }
}
