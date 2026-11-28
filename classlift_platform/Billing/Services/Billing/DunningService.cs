using Billing.Data;
using Microsoft.EntityFrameworkCore;
using Billing.Constants;

namespace Billing.Services.Billing
{
    public class DunningService
    {
        private readonly BillingDbContext _context;

        public DunningService(BillingDbContext context)
        {
            _context = context;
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
