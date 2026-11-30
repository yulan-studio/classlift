using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Billing.Data;

#nullable disable

namespace Billing.Migrations;

[DbContext(typeof(BillingDbContext))]
[Migration("20261129120000_AddFeatures14And15ToPlans")]
public partial class AddFeatures14And15ToPlans : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(@"
            INSERT INTO planfeatures (PlanID, FeatureID, IsLocked, CreatedAt)
            SELECT 1, 14, 0, CURRENT_TIMESTAMP
            WHERE NOT EXISTS (SELECT 1 FROM planfeatures WHERE PlanID = 1 AND FeatureID = 14);

            INSERT INTO planfeatures (PlanID, FeatureID, IsLocked, CreatedAt)
            SELECT 2, 14, 0, CURRENT_TIMESTAMP
            WHERE NOT EXISTS (SELECT 1 FROM planfeatures WHERE PlanID = 2 AND FeatureID = 14);

            INSERT INTO planfeatures (PlanID, FeatureID, IsLocked, CreatedAt)
            SELECT 3, 14, 0, CURRENT_TIMESTAMP
            WHERE NOT EXISTS (SELECT 1 FROM planfeatures WHERE PlanID = 3 AND FeatureID = 14);

            INSERT INTO planfeatures (PlanID, FeatureID, IsLocked, CreatedAt)
            SELECT 1, 15, 0, CURRENT_TIMESTAMP
            WHERE NOT EXISTS (SELECT 1 FROM planfeatures WHERE PlanID = 1 AND FeatureID = 15);

            INSERT INTO planfeatures (PlanID, FeatureID, IsLocked, CreatedAt)
            SELECT 2, 15, 0, CURRENT_TIMESTAMP
            WHERE NOT EXISTS (SELECT 1 FROM planfeatures WHERE PlanID = 2 AND FeatureID = 15);

            INSERT INTO planfeatures (PlanID, FeatureID, IsLocked, CreatedAt)
            SELECT 3, 15, 0, CURRENT_TIMESTAMP
            WHERE NOT EXISTS (SELECT 1 FROM planfeatures WHERE PlanID = 3 AND FeatureID = 15);
        ");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(@"
            DELETE FROM planfeatures
            WHERE (PlanID, FeatureID) IN ((1, 14), (2, 14), (3, 14),
                                          (1, 15), (2, 15), (3, 15));
        ");
    }
}
