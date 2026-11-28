namespace Billing.Models;

/// <summary>
/// Stores the durable state of a manually managed organization cancellation.
/// Stripe cancellation is asynchronous, so the request must survive page
/// reloads, application restarts, and delayed or repeated webhooks.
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
    public ICollection<SubscriptionCancellationRequestItem> Items { get; set; } = new List<SubscriptionCancellationRequestItem>();
}
