
﻿using Billing.Services.Billing;

namespace Billing.Services.Jobs
{
    public class DailyDunningJob
    {
        private readonly DunningService _dunningService;

        public DailyDunningJob(DunningService dunningService)
        {
            _dunningService = dunningService;
        }

        public async Task RunAsync()
        {
            await _dunningService.MarkOverdueInvoicesAsync();
        }
    }
}
