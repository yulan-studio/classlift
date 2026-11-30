using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Billing.Migrations;

public partial class AllowMultipleInvoicesPerBillingPeriod : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "UX_Invoice_Subscription_BillingPeriod",
            table: "invoices");

        migrationBuilder.CreateIndex(
            name: "IDX_Invoice_Subscription_BillingPeriod",
            table: "invoices",
            columns: new[] { "OrganizationSubscriptionID", "BillingPeriodStart", "BillingPeriodEnd" });
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "IDX_Invoice_Subscription_BillingPeriod",
            table: "invoices");

        migrationBuilder.CreateIndex(
            name: "UX_Invoice_Subscription_BillingPeriod",
            table: "invoices",
            columns: new[] { "OrganizationSubscriptionID", "BillingPeriodStart", "BillingPeriodEnd" },
            unique: true);
    }
}
