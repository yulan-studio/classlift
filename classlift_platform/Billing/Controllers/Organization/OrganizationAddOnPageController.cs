using Billing.Configuration;
using Billing.Data;
using Billing.Services.Billing;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Stripe;

namespace Billing.Controllers;

[Authorize(Policy = OrganizationAuthorization.Policy)]
[Route("organization/addons")]
public sealed class OrganizationAddOnPageController : Controller
{
    private readonly BillingDbContext _context;
    private readonly OrganizationService _organizationService;

    public OrganizationAddOnPageController(BillingDbContext context, OrganizationService organizationService)
    {
        _context = context;
        _organizationService = organizationService;
    }

    [HttpGet("activity-management")]
    public async Task<IActionResult> ActivityManagement(CancellationToken cancellationToken)
    {
        var userId = OrganizationAuthorization.GetUserId(User);
        if (userId == null || !await _context.OrganizationAdmins.AnyAsync(
                a => a.UserId == userId && a.IsActive, cancellationToken))
            return Forbid();

        return View("~/Views/Organization/AddOns/ActivityManagement.cshtml");
    }

    [HttpPost("{subscriptionId:int}/cancel")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> CancelAddOn(int subscriptionId, CancellationToken cancellationToken)
    {
        var organizationId = await GetOrganizationIdAsync(cancellationToken);
        if (organizationId == null) return Forbid();

        try
        {
            await _organizationService.RequestOrganizationAddOnCancellationAsync(
                organizationId.Value, subscriptionId, cancellationToken);
            TempData["Success"] = "This Add-on will be cancelled at the end of the current billing period.";
        }
        catch (InvalidOperationException ex)
        {
            TempData["Error"] = ex.Message;
        }
        catch (StripeException)
        {
            TempData["Error"] = "Stripe could not schedule this Add-on cancellation. Please try again.";
        }

        return Redirect("/organization/addons");
    }

    private async Task<int?> GetOrganizationIdAsync(CancellationToken cancellationToken)
    {
        var userId = OrganizationAuthorization.GetUserId(User);
        if (userId == null) return null;

        return await _context.OrganizationAdmins
            .Where(a => a.UserId == userId && a.IsActive)
            .Select(a => (int?)a.OrganizationId)
            .FirstOrDefaultAsync(cancellationToken);
    }
}
