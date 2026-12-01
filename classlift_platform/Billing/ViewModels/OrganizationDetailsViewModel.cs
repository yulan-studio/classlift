using Billing.Models;

namespace Billing.ViewModels
{
    public class OrganizationDetailsViewModel
    {
        public Organization Organization { get; set; } = null!;

        public List<OrganizationSubscription> Subscriptions { get; set; } = new();

        public List<Invoice> Invoices { get; set; } = new();

        public List<Payment> Payments { get; set; } = new();

        // 当前机构的 Add-on 订阅，供 ClassLift 管理员逐项取消。
        public List<OrganizationAddOnSubscription> AddOnSubscriptions { get; set; } = new();

        // 当前未完成取消请求中的明细状态。
        public List<SubscriptionCancellationRequestItem> CancellationItems { get; set; } = new();

        public Tenantregistry? Tenant { get; set; }

        public decimal TotalRevenue { get; set; }

        public List<OrganizationAdminRow> OrganizationAdmins { get; set; } = new();
        public List<FeatureAccessItem> IncludedFeatures { get; set; } = new();
        public List<FeatureAccessItem> ExcludedFeatures { get; set; } = new();
        public List<Subscriptionplan> Plans { get; set; } = new();
        public int CoachCount { get; set; }
        public PendingPlanChange? PendingPlanChange { get; set; }
    }
}
