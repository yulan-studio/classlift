using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Billing.Migrations
{
    /// <inheritdoc />
    public partial class AddConsistentSubscriptionInvoiceFields : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "PaymentFailedAt",
                table: "invoices",
                type: "datetime",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "StripeSubscriptionId",
                table: "invoices",
                type: "varchar(255)",
                maxLength: 255,
                nullable: true,
                collation: "utf8mb4_0900_ai_ci")
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.AddColumn<DateTime>(
                name: "GracePeriodEndDate",
                table: "addon_invoices",
                type: "datetime",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "PastDueSince",
                table: "addon_invoices",
                type: "datetime",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "PaymentFailedAt",
                table: "invoices");

            migrationBuilder.DropColumn(
                name: "StripeSubscriptionId",
                table: "invoices");

            migrationBuilder.DropColumn(
                name: "GracePeriodEndDate",
                table: "addon_invoices");

            migrationBuilder.DropColumn(
                name: "PastDueSince",
                table: "addon_invoices");
        }
    }
}
