using Billing.Services.Jobs;
using Microsoft.AspNetCore.Mvc;

namespace Billing.Controllers
{
    //[Route("[controller]")]
    [Route("Billing")]
    public class BillingController : Controller
    {
        private readonly DailyBillingJob _dailyBillingJob;

        public BillingController(DailyBillingJob dailyBillingJob)
        {
            _dailyBillingJob = dailyBillingJob;
        }

        [HttpGet("")]
        public IActionResult Index()
        {
            return View();
        }

        [HttpPost("RunDailyJob")]
        public async Task<IActionResult> RunDailyJob()
        {
            await _dailyBillingJob.RunAsync();

            TempData["Success"] = "Daily billing completed successfully.";

            return RedirectToAction(nameof(Index));
        }

    }
}
