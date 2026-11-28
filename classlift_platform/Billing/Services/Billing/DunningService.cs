using Billing.Data;
using Microsoft.EntityFrameworkCore;
using Billing.Constants;
using Billing.Services.Integrations;

namespace Billing.Services.Billing
{
    public class DunningService
    {
        private readonly BillingDbContext _context;
        private readonly StripeService _stripe;

        public DunningService(BillingDbContext context, StripeService stripe)
        {
            _context = context;
            _stripe = stripe;
        }

        public async Task<int> ProcessPastDueInvoicesAsync()
        {
            var cancelled = 0;
            var now = DateTime.UtcNow;

            var expiredGracePeriods = await _context.Invoices
                .Where(i =>
                    i.InvoiceStatus == InvoiceStatus.Overdue &&
                    i.TotalAmount > 0 &&
                    i.GracePeriodEndDate != null &&
                    i.GracePeriodEndDate <= now)
                .Include(i => i.OrganizationSubscription)
                .ToListAsync();

            foreach (var invoice in expiredGracePeriods)
            {
                var subscription = invoice.OrganizationSubscription;
                if (subscription.Status == SubscriptionStatus.Cancelled)
                    continue;

                // Grace Period 已结束。先立即取消 Stripe Subscription，防止
                // 本地状态必须等待 customer.subscription.deleted Webhook，
                // 不能在 Stripe API 请求成功后直接假设远程状态已经完成。
                if (!string.IsNullOrWhiteSpace(subscription.StripeSubscriptionId))
                {
                    await _stripe.CancelStripeSubscriptionAsync(
                        subscription.StripeSubscriptionId,
                        immediately: true);
                    cancelled++;
                    continue;
                }

                // 没有 Stripe Subscription ID 只可能是旧数据或迁移前记录。
                // 这类记录无法等待 Stripe Webhook，因此保留本地兜底取消。
                subscription.Status = SubscriptionStatus.Cancelled;
                subscription.AutoRenew = 0;
                subscription.CancelAtPeriodEnd = false;
                subscription.EndDate ??= now;
                subscription.UpdatedAt = now;
                cancelled++;
            }

            await _context.SaveChangesAsync();
            return cancelled;
        }

        // Compatibility wrapper for existing job callers.
        public Task<int> MarkOverdueInvoicesAsync() => ProcessPastDueInvoicesAsync();
    }
}
