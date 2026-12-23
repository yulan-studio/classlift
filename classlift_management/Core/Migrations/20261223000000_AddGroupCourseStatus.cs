using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Core.Migrations
{
    public partial class AddGroupCourseStatus : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "CourseStatus",
                table: "courses",
                type: "varchar(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "Active");

            migrationBuilder.Sql("UPDATE courses SET CourseStatus = CASE WHEN IsActive = 1 THEN 'Active' ELSE 'Inactive' END WHERE CourseType = 'Group'");
            migrationBuilder.Sql("UPDATE courses SET CourseStatus = CASE WHEN IsActive = 1 THEN 'Active' ELSE 'Inactive' END WHERE CourseType <> 'Group'");
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "CourseStatus",
                table: "courses");
        }
    }
}
