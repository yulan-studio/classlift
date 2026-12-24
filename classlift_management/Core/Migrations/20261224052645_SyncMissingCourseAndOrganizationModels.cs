using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Core.Migrations
{
    /// <inheritdoc />
    public partial class SyncMissingCourseAndOrganizationModels : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "CourseStatus",
                table: "courses",
                type: "varchar(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "Active")
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.AddColumn<int>(
                name: "ActivityEnrollmentID",
                table: "child_balance",
                type: "int",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "organization_settings",
                columns: table => new
                {
                    OrganizationSettingsID = table.Column<int>(type: "int", nullable: false),
                    OrganizationType = table.Column<string>(type: "varchar(40)", maxLength: 40, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    ProviderSingular = table.Column<string>(type: "varchar(40)", maxLength: 40, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    ProviderPlural = table.Column<string>(type: "varchar(40)", maxLength: 40, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    ParticipantSingular = table.Column<string>(type: "varchar(40)", maxLength: 40, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    ParticipantPlural = table.Column<string>(type: "varchar(40)", maxLength: 40, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    ParticipantsRequireParentSupport = table.Column<bool>(type: "tinyint(1)", nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    UpdatedAtUtc = table.Column<DateTime>(type: "datetime(6)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_organization_settings", x => x.OrganizationSettingsID);
                })
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.CreateIndex(
                name: "IX_child_balance_ActivityEnrollmentID",
                table: "child_balance",
                column: "ActivityEnrollmentID");

            migrationBuilder.AddForeignKey(
                name: "FK_child_balance_activity_enrollments_ActivityEnrollmentID",
                table: "child_balance",
                column: "ActivityEnrollmentID",
                principalTable: "activity_enrollments",
                principalColumn: "EnrollmentID");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_child_balance_activity_enrollments_ActivityEnrollmentID",
                table: "child_balance");

            migrationBuilder.DropTable(
                name: "organization_settings");

            migrationBuilder.DropIndex(
                name: "IX_child_balance_ActivityEnrollmentID",
                table: "child_balance");

            migrationBuilder.DropColumn(
                name: "CourseStatus",
                table: "courses");

            migrationBuilder.DropColumn(
                name: "ActivityEnrollmentID",
                table: "child_balance");
        }
    }
}
