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
            var now = DateTime.UtcNow;

            var expiredGracePeriods = await _context.Invoices
                .Where(i =>
                    i.InvoiceStatus == InvoiceStatus.Overdue &&
                    i.TotalAmount > 0 &&
                    i.GracePeriodEndDate != null &&
                    i.GracePeriodEndDate <= now)
                .Include(i => i.OrganizationSubscription)
                .ToListAsync();

            // 第一阶段不自动取消 Stripe Subscription，也不直接修改本地订阅。
            // Grace Period 到期后只保留 Invoice 的 Overdue 状态，等待 ClassLift
            // 管理员在 Organization Details 页面手动发起取消。
            return expiredGracePeriods.Count(i =>
                i.OrganizationSubscription != null &&
                i.OrganizationSubscription.Status != SubscriptionStatus.Cancelled);
        }

        // Compatibility wrapper for existing job callers.
        public Task<int> MarkOverdueInvoicesAsync() => ProcessPastDueInvoicesAsync();
    }
}
