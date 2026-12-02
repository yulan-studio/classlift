using Billing.Configuration;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Billing.Controllers;

[Authorize(Policy = OrganizationAuthorization.Policy)]
[Route("organization")]
public sealed class OrganizationPaymentController : Controller
{
    [HttpGet("payment")]
    public IActionResult Payment(string? payment)
    {
        ViewData["PaymentStatus"] = payment;
        return View("~/Views/Organization/Payment/Index.cshtml");
    }
}
