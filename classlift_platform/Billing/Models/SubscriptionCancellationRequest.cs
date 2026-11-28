namespace Billing.Models;

/// <summary>
/// 保存一次机构取消流程的持久化状态。
/// Stripe 的取消操作是异步的，因此不能只依赖当前 HTTP 请求的内存状态；
/// 即使页面刷新、应用重启，或者 Webhook 延迟/重复到达，系统仍然可以继续处理。
/// </summary>
public sealed class SubscriptionCancellationRequest
{
    public int SubscriptionCancellationRequestId { get; set; }
    public int OrganizationId { get; set; }
    public string CancellationType { get; set; } = "ClassLiftForced";
    public string Status { get; set; } = "Pending";
    public string? RequestedByUserId { get; set; }
    public string? Reason { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime? AddOnsCompletedAt { get; set; }
    public DateTime? PlanCancellationRequestedAt { get; set; }
    public DateTime? CompletedAt { get; set; }
    public string? LastError { get; set; }
    public int RetryCount { get; set; }

    public Organization Organization { get; set; } = null!;
    // 一次取消请求可以包含多个 Add-on 和一个 Plan，因此使用明细集合记录每一项。
    public ICollection<SubscriptionCancellationRequestItem> Items { get; set; } = new List<SubscriptionCancellationRequestItem>();
}
