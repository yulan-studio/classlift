using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Core.Migrations;

public partial class AddOrganizationSettings : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "organization_settings",
            columns: table => new
            {
                OrganizationSettingsID = table.Column<int>(type: "int", nullable: false),
                OrganizationType = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                ProviderSingular = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                ProviderPlural = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                ParticipantSingular = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                ParticipantPlural = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                ParticipantsRequireParentSupport = table.Column<bool>(type: "bit", nullable: false),
                CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                UpdatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false)
            },
            constraints: table => table.PrimaryKey("PK_organization_settings", x => x.OrganizationSettingsID));
    }

    protected override void Down(MigrationBuilder migrationBuilder) =>
        migrationBuilder.DropTable(name: "organization_settings");
}
