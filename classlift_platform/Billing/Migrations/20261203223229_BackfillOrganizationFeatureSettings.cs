using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Billing.Migrations
{
    /// <inheritdoc />
    public partial class BackfillOrganizationFeatureSettings : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Materialize the previous implicit default for every active
            // organization and every Feature included by its current Plan.
            // Existing explicit settings are preserved.
            migrationBuilder.Sql(@"
                INSERT INTO organization_feature_settings
                    (OrganizationID, FeatureID, IsEnabled)
                SELECT
                    o.OrganizationID,
                    pf.FeatureID,
                    1
                FROM organizations o
                INNER JOIN planfeatures pf
                    ON pf.PlanID = o.CurrentPlanID
                LEFT JOIN organization_feature_settings ofs
                    ON ofs.OrganizationID = o.OrganizationID
                   AND ofs.FeatureID = pf.FeatureID
                WHERE o.IsActive = 1
                  AND o.CurrentPlanID IS NOT NULL
                  AND ofs.OrganizationFeatureSettingID IS NULL;");

            migrationBuilder.AlterColumn<bool>(
                name: "IsEnabled",
                table: "organization_feature_settings",
                type: "tinyint(1)",
                nullable: false,
                defaultValue: false,
                oldClrType: typeof(bool),
                oldType: "tinyint(1)",
                oldDefaultValue: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<bool>(
                name: "IsEnabled",
                table: "organization_feature_settings",
                type: "tinyint(1)",
                nullable: false,
                defaultValue: true,
                oldClrType: typeof(bool),
                oldType: "tinyint(1)",
                oldDefaultValue: false);
        }
    }
}
