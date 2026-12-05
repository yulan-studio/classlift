namespace Billing.Models;

public sealed class StripeWebhookEvent
{
    public string EventId { get; set; } = null!;
    public string EventType { get; set; } = null!;
    public DateTime ReceivedAt { get; set; }
    public DateTime ProcessedAt { get; set; }
}
