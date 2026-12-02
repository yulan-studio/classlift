using Billing.Configuration;
using Billing.Data;
using Billing.Constants;
using Billing.Services.Billing;
using Billing.ViewModels;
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

    [HttpGet("")]
    public async Task<IActionResult> AddOns(CancellationToken cancellationToken)
    {
        var organizationId = await GetOrganizationIdAsync(cancellationToken);
        if (organizationId == null) return Forbid();

        var organization = await _context.Organizations.Include(o => o.CurrentPlan)
            .FirstOrDefaultAsync(o => o.OrganizationId == organizationId, cancellationToken);
        if (organization == null) return NotFound();

        var subscription = await _context.OrganizationSubscriptions.Include(s => s.Plan)
            .Where(s => s.OrganizationId == organizationId)
            .OrderByDescending(s => s.CreatedAt).FirstOrDefaultAsync(cancellationToken);
        var addOnInvoices = await _context.AddOnInvoices.Include(i => i.AddOn)
            .Where(i => i.OrganizationId == organizationId)
            .OrderByDescending(i => i.CreatedAt).ToListAsync(cancellationToken);
        var addOns = await _context.AddOns.AsNoTracking().Where(a => a.IsActive)
            .Select(a => new
            {
                AddOn = a,
                IsEligible = subscription != null && _context.PlanAddOnEligibilities.Any(e =>
                    e.PlanId == subscription.PlanId && e.AddOnId == a.AddOnId && e.IsEligible)
            }).ToListAsync(cancellationToken);
        var activeAddOnSubscriptions = await _context.OrganizationAddOnSubscriptions
            .Where(s => s.OrganizationId == organizationId &&
                (s.Status == AddOnStatus.Active || s.Status == AddOnStatus.Trial || s.Status == AddOnStatus.PastDue))
            .ToDictionaryAsync(s => s.AddOnId, cancellationToken);
        var cancelledAddOnSubscriptions = await _context.OrganizationAddOnSubscriptions.Include(s => s.AddOn)
            .Where(s => s.OrganizationId == organizationId && s.Status == AddOnStatus.Active && s.CancelAtPeriodEnd)
            .ToListAsync(cancellationToken);

        return View("~/Views/Organization/AddOns/Index.cshtml", new OrganizationAddOnsViewModel
        {
            Organization = organization,
            AddOnInvoices = addOnInvoices,
            AddOns = addOns.Where(item => item.IsEligible || activeAddOnSubscriptions.ContainsKey(item.AddOn.AddOnId))
                .Select(item => new OrganizationAddOnViewModel
                {
                    SubscriptionId = activeAddOnSubscriptions.TryGetValue(item.AddOn.AddOnId, out var sub)
                        ? sub.OrganizationAddOnSubscriptionId : null,
                    AddOnKey = item.AddOn.AddOnKey, Name = item.AddOn.Name,
                    Status = activeAddOnSubscriptions.TryGetValue(item.AddOn.AddOnId, out sub)
                        ? sub.Status : "Not purchased",
                    IsEligible = item.IsEligible, CancelAtPeriodEnd = sub?.CancelAtPeriodEnd == true,
                    CurrentPeriodEnd = sub?.CurrentPeriodEnd,
                    ManagementUrl = item.AddOn.AddOnKey == FeatureKeys.ActivityManagement
                        ? "/organization/addons/activity-management" : "/organization/plan"
                }).ToList(),
            CancelledAddOns = cancelledAddOnSubscriptions.Select(sub => new OrganizationAddOnViewModel
            {
                AddOnKey = sub.AddOn.AddOnKey, Name = sub.AddOn.Name, Status = sub.Status,
                CancelAtPeriodEnd = true, CurrentPeriodEnd = sub.CurrentPeriodEnd,
                ManagementUrl = sub.AddOn.AddOnKey == FeatureKeys.ActivityManagement
                    ? "/organization/addons/activity-management" : "/organization/plan"
            }).ToList()
        });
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
