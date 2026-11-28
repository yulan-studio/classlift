using Billing.Services.Billing;
using System.Text;

namespace Billing.Services.Jobs
{
    public class DailyBillingJob
    {
        private readonly InvoiceService _invoiceService;
        private readonly BillingRunService _billingRunService;
        private readonly global::Billing.Services.Provisioning.UnverifiedTenantCleanupService _unverifiedTenantCleanupService;
        
        private readonly ILogger<DailyBillingJob> _logger;

        public DailyBillingJob(
            InvoiceService invoiceService,
            BillingRunService billingRunService,
            global::Billing.Services.Provisioning.UnverifiedTenantCleanupService unverifiedTenantCleanupService,
            ILogger<DailyBillingJob> logger)
        {
            _invoiceService = invoiceService;
            _billingRunService = billingRunService;
            _unverifiedTenantCleanupService = unverifiedTenantCleanupService;
            _logger = logger;
        }

        public async Task RunAsync()
        {
            var run = await _billingRunService.StartRunAsync("DailyBilling");

            _logger.LogInformation(
                "Daily Billing Job started at {Time}.",
                DateTime.UtcNow);

            try
            {
                var activated = await _invoiceService.ActivateExpiredTrialsAsync();
                //var deletedUnverified = await _unverifiedTenantCleanupService.DeleteExpiredUnverifiedTenantsAsync();
                var deletedUnverified = 0;

				// DailyBilling 只负责把已结束的 Trial 转换为正式 Active Plan。
				// PastDue 宽限期和自动取消由独立的 daily-dunning 任务处理。
				await _billingRunService.CompleteRunAsync(run, activated, 0, 0);
                _logger.LogInformation(
                    "Daily Billing Job completed successfully at {Time}. Deleted {DeletedUnverified} unverified tenant databases.",
                    DateTime.UtcNow,
                    deletedUnverified);
            }
            catch (Exception ex)
            {
                _logger.LogError(
                    ex,
                    "Daily Billing Job failed at {Time}.",
                    DateTime.UtcNow);

                throw;
            }
        }
    }
}
