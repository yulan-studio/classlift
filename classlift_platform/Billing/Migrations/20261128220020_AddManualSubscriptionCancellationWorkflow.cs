using System;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Billing.Migrations
{
    /// <inheritdoc />
    public partial class AddManualSubscriptionCancellationWorkflow : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "subscription_cancellation_requests",
                columns: table => new
                {
                    SubscriptionCancellationRequestID = table.Column<int>(type: "int", nullable: false)
                        .Annotation("MySql:ValueGenerationStrategy", MySqlValueGenerationStrategy.IdentityColumn),
                    OrganizationID = table.Column<int>(type: "int", nullable: false),
                    CancellationType = table.Column<string>(type: "varchar(50)", maxLength: 50, nullable: false, collation: "utf8mb4_0900_ai_ci")
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    Status = table.Column<string>(type: "varchar(50)", maxLength: 50, nullable: false, collation: "utf8mb4_0900_ai_ci")
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    RequestedByUserId = table.Column<string>(type: "varchar(255)", maxLength: 255, nullable: true, collation: "utf8mb4_0900_ai_ci")
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    Reason = table.Column<string>(type: "varchar(1000)", maxLength: 1000, nullable: true, collation: "utf8mb4_0900_ai_ci")
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    CreatedAt = table.Column<DateTime>(type: "datetime", nullable: false, defaultValueSql: "CURRENT_TIMESTAMP"),
                    AddOnsCompletedAt = table.Column<DateTime>(type: "datetime", nullable: true),
                    PlanCancellationRequestedAt = table.Column<DateTime>(type: "datetime", nullable: true),
                    CompletedAt = table.Column<DateTime>(type: "datetime", nullable: true),
                    LastError = table.Column<string>(type: "varchar(2000)", maxLength: 2000, nullable: true, collation: "utf8mb4_0900_ai_ci")
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    RetryCount = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_subscription_cancellation_requests", x => x.SubscriptionCancellationRequestID);
                    table.ForeignKey(
                        name: "FK_subscription_cancellation_requests_organizations_Organizatio~",
                        column: x => x.OrganizationID,
                        principalTable: "organizations",
                        principalColumn: "OrganizationID",
                        onDelete: ReferentialAction.Cascade);
                })
                .Annotation("MySql:CharSet", "utf8mb4")
                .Annotation("Relational:Collation", "utf8mb4_0900_ai_ci");

            migrationBuilder.CreateTable(
                name: "subscription_cancellation_request_items",
                columns: table => new
                {
                    SubscriptionCancellationRequestItemID = table.Column<int>(type: "int", nullable: false)
                        .Annotation("MySql:ValueGenerationStrategy", MySqlValueGenerationStrategy.IdentityColumn),
                    SubscriptionCancellationRequestID = table.Column<int>(type: "int", nullable: false),
                    Scope = table.Column<string>(type: "varchar(20)", maxLength: 20, nullable: false, collation: "utf8mb4_0900_ai_ci")
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    OrganizationSubscriptionId = table.Column<int>(type: "int", nullable: true),
                    OrganizationAddOnSubscriptionId = table.Column<int>(type: "int", nullable: true),
                    StripeSubscriptionId = table.Column<string>(type: "varchar(255)", maxLength: 255, nullable: true, collation: "utf8mb4_0900_ai_ci")
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    Status = table.Column<string>(type: "varchar(50)", maxLength: 50, nullable: false, collation: "utf8mb4_0900_ai_ci")
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    CancellationRequestedAt = table.Column<DateTime>(type: "datetime", nullable: true),
                    CancelledAt = table.Column<DateTime>(type: "datetime", nullable: true),
                    LastError = table.Column<string>(type: "varchar(2000)", maxLength: 2000, nullable: true, collation: "utf8mb4_0900_ai_ci")
                        .Annotation("MySql:CharSet", "utf8mb4")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_subscription_cancellation_request_items", x => x.SubscriptionCancellationRequestItemID);
                    table.ForeignKey(
                        name: "FK_subscription_cancellation_request_items_organization_addon_s~",
                        column: x => x.OrganizationAddOnSubscriptionId,
                        principalTable: "organization_addon_subscriptions",
                        principalColumn: "OrganizationAddOnSubscriptionID",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_subscription_cancellation_request_items_organization_subscri~",
                        column: x => x.OrganizationSubscriptionId,
                        principalTable: "organization_subscriptions",
                        principalColumn: "OrganizationSubscriptionID",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_subscription_cancellation_request_items_subscription_cancell~",
                        column: x => x.SubscriptionCancellationRequestID,
                        principalTable: "subscription_cancellation_requests",
                        principalColumn: "SubscriptionCancellationRequestID",
                        onDelete: ReferentialAction.Cascade);
                })
                .Annotation("MySql:CharSet", "utf8mb4")
                .Annotation("Relational:Collation", "utf8mb4_0900_ai_ci");

            migrationBuilder.CreateIndex(
                name: "IX_subscription_cancellation_request_items_OrganizationAddOnSub~",
                table: "subscription_cancellation_request_items",
                column: "OrganizationAddOnSubscriptionId");

            migrationBuilder.CreateIndex(
                name: "IX_subscription_cancellation_request_items_OrganizationSubscrip~",
                table: "subscription_cancellation_request_items",
                column: "OrganizationSubscriptionId");

            migrationBuilder.CreateIndex(
                name: "IX_subscription_cancellation_request_items_StripeSubscriptionId",
                table: "subscription_cancellation_request_items",
                column: "StripeSubscriptionId");

            migrationBuilder.CreateIndex(
                name: "IX_subscription_cancellation_request_items_SubscriptionCancella~",
                table: "subscription_cancellation_request_items",
                column: "SubscriptionCancellationRequestID");

            migrationBuilder.CreateIndex(
                name: "IX_subscription_cancellation_requests_OrganizationID_Status",
                table: "subscription_cancellation_requests",
                columns: new[] { "OrganizationID", "Status" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "subscription_cancellation_request_items");

            migrationBuilder.DropTable(
                name: "subscription_cancellation_requests");
        }
    }
}
