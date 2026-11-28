namespace Billing.Models;

/// <summary>
/// Tracks one Plan or Add-on cancellation inside a cancellation request.
/// </summary>
public sealed class SubscriptionCancellationRequestItem
{
    public int SubscriptionCancellationRequestItemId { get; set; }
    public int SubscriptionCancellationRequestId { get; set; }
    public string Scope { get; set; } = null!;
    public int? OrganizationSubscriptionId { get; set; }
    public int? OrganizationAddOnSubscriptionId { get; set; }
    public string? StripeSubscriptionId { get; set; }
    public string Status { get; set; } = "Pending";
    public DateTime? CancellationRequestedAt { get; set; }
    public DateTime? CancelledAt { get; set; }
    public string? LastError { get; set; }

    public SubscriptionCancellationRequest Request { get; set; } = null!;
    public OrganizationSubscription? OrganizationSubscription { get; set; }
    public OrganizationAddOnSubscription? OrganizationAddOnSubscription { get; set; }
}
