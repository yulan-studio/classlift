using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Billing.Data;

#nullable disable

namespace Billing.Migrations;

[DbContext(typeof(BillingDbContext))]
[Migration("20261204090000_RenameParentRegistrationDeletionFeature")]
public partial class RenameParentRegistrationDeletionFeature : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(@"
            UPDATE features
            SET FeatureKey = 'self_service_registration_cancellation',
                FeatureName = 'Self-Service Registration Cancellation'
            WHERE FeatureKey = 'parent_registration_deletion';
        ");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(@"
            UPDATE features
            SET FeatureKey = 'parent_registration_deletion',
                FeatureName = 'Parent Registration Deletion'
            WHERE FeatureKey = 'self_service_registration_cancellation';
        ");
    }
}
