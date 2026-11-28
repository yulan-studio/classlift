using Billing.Services.Jobs;
using Microsoft.AspNetCore.Mvc;

namespace Billing.Controllers
{
    //[Route("[controller]")]
    [Route("Billing")]
    public class BillingController : Controller
    {

        public BillingController()
        {
        }

        [HttpGet("")]
        public IActionResult Index()
        {
            return View();
        }

    }
}
