namespace Billing.Models;

/// <summary>
/// 记录一次取消请求中的一个 Plan 或 Add-on。
/// 每个订阅项目独立等待自己的 Stripe customer.subscription.deleted Webhook。
/// </summary>
public sealed class SubscriptionCancellationRequestItem
{
    public int SubscriptionCancellationRequestItemId { get; set; }
    public int SubscriptionCancellationRequestId { get; set; }
    public string Scope { get; set; } = null!;
    public int? OrganizationSubscriptionId { get; set; }
    public int? OrganizationAddOnSubscriptionId { get; set; }
    public string? StripeSubscriptionId { get; set; }
    // Pending、CancellationRequested、Cancelled、Failed 等状态只描述这一项，
    // 不代表整个机构取消流程的状态。
    public string Status { get; set; } = "Pending";
    public DateTime? CancellationRequestedAt { get; set; }
    public DateTime? CancelledAt { get; set; }
    public string? LastError { get; set; }

    public SubscriptionCancellationRequest Request { get; set; } = null!;
    public OrganizationSubscription? OrganizationSubscription { get; set; }
    public OrganizationAddOnSubscription? OrganizationAddOnSubscription { get; set; }
}
