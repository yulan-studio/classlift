using Microsoft.AspNetCore.Mvc.Rendering;

namespace Billing.ViewModels
{
    public class FeatureAccessAdminViewModel
    {
        public int? SelectedOrganizationId { get; set; }

        public string? OrganizationName { get; set; }

        public string? PlanName { get; set; }

        public List<SelectListItem> Organizations { get; set; } = new();

        public List<FeatureAccessItem> Features { get; set; } = new();
        public List<FeatureAccessItem> IncludedFeatures { get; set; } = new();
        public List<FeatureAccessItem> ExcludedFeatures { get; set; } = new();
        public List<OrganizationAddOnAccessItem> PurchasedAddOns { get; set; } = new();
        public List<OrganizationAddOnAccessItem> EligibleAddOns { get; set; } = new();
    }

    public class FeatureAccessItem
    {
        public string PlanName { get; set; } = "";
        public string Description { get; set; } = "";
        public string FeatureKey { get; set; } = "";
        public string FeatureName { get; set; } = "";
        public bool HasAccess { get; set; }
        public bool IsOrganizationConfigurable { get; set; }
        public bool IsEnabled { get; set; }
        public List<string> IncludedInPlans { get; set; } = new();
    }

    public class OrganizationAddOnAccessItem
    {
        public string AddOnName { get; set; } = "";
        public string Description { get; set; } = "";
        public string AddOnKey { get; set; } = "";
        public string FeatureName { get; set; } = "";
        public string FeatureKey { get; set; } = "";
        public string Status { get; set; } = "";
        public decimal MonthlyPrice { get; set; }
        public string Currency { get; set; } = "CAD";
    }
}
