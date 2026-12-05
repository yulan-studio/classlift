using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Billing.Migrations
{
    /// <inheritdoc />
    public partial class AddTrialFieldsToOrganizationAddOnSubscriptions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<sbyte>(
                name: "IsTrial",
                table: "organization_addon_subscriptions",
                type: "tinyint",
                nullable: false,
                defaultValue: (sbyte)0);

            migrationBuilder.AddColumn<DateTime>(
                name: "TrialEndDate",
                table: "organization_addon_subscriptions",
                type: "datetime(6)",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "TrialStartDate",
                table: "organization_addon_subscriptions",
                type: "datetime(6)",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "IsTrial",
                table: "organization_addon_subscriptions");

            migrationBuilder.DropColumn(
                name: "TrialEndDate",
                table: "organization_addon_subscriptions");

            migrationBuilder.DropColumn(
                name: "TrialStartDate",
                table: "organization_addon_subscriptions");
        }
    }
}
