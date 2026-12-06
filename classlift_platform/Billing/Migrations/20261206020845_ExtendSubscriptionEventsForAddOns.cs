using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Billing.Migrations
{
    /// <inheritdoc />
    public partial class ExtendSubscriptionEventsForAddOns : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "AddOnID",
                table: "subscription_events",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "OrganizationAddOnSubscriptionID",
                table: "subscription_events",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Scope",
                table: "subscription_events",
                type: "varchar(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "Plan",
                collation: "utf8mb4_0900_ai_ci")
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.CreateIndex(
                name: "IDX_SubEvents_AddOnSubscriptionID",
                table: "subscription_events",
                column: "OrganizationAddOnSubscriptionID");

            migrationBuilder.CreateIndex(
                name: "IX_subscription_events_AddOnID",
                table: "subscription_events",
                column: "AddOnID");

            migrationBuilder.AddForeignKey(
                name: "FK_SubEvents_AddOnSubscriptions",
                table: "subscription_events",
                column: "OrganizationAddOnSubscriptionID",
                principalTable: "organization_addon_subscriptions",
                principalColumn: "OrganizationAddOnSubscriptionID",
                onDelete: ReferentialAction.SetNull);

            migrationBuilder.AddForeignKey(
                name: "FK_SubEvents_AddOns",
                table: "subscription_events",
                column: "AddOnID",
                principalTable: "addons",
                principalColumn: "AddOnID",
                onDelete: ReferentialAction.SetNull);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_SubEvents_AddOnSubscriptions",
                table: "subscription_events");

            migrationBuilder.DropForeignKey(
                name: "FK_SubEvents_AddOns",
                table: "subscription_events");

            migrationBuilder.DropIndex(
                name: "IDX_SubEvents_AddOnSubscriptionID",
                table: "subscription_events");

            migrationBuilder.DropIndex(
                name: "IX_subscription_events_AddOnID",
                table: "subscription_events");

            migrationBuilder.DropColumn(
                name: "AddOnID",
                table: "subscription_events");

            migrationBuilder.DropColumn(
                name: "OrganizationAddOnSubscriptionID",
                table: "subscription_events");

            migrationBuilder.DropColumn(
                name: "Scope",
                table: "subscription_events");
        }
    }
}
