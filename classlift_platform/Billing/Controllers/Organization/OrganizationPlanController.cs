using Billing.Configuration;
using Billing.Constants;
using Billing.Data;
using Billing.Services.Billing;
using Billing.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Billing.Controllers;

[Authorize(Policy = OrganizationAuthorization.Policy)]
[Route("organization")]
public sealed class OrganizationPlanController : Controller
{
    private readonly BillingDbContext _context;

    public OrganizationPlanController(BillingDbContext context) => _context = context;

    [HttpGet("plan")]
    public async Task<IActionResult> Plan(CancellationToken cancellationToken)
    {
        var organizationId = await GetOrganizationIdAsync(cancellationToken);
        if (organizationId == null) return Forbid();

        var organization = await _context.Organizations.Include(o => o.CurrentPlan)
            .FirstOrDefaultAsync(o => o.OrganizationId == organizationId, cancellationToken);
        if (organization == null) return NotFound();

        var invoices = await _context.Invoices.Include(i => i.Plan)
            .Where(i => i.OrganizationId == organizationId)
            .OrderByDescending(i => i.GeneratedAt).ToListAsync(cancellationToken);
        var payments = await _context.Payments.Include(p => p.Invoice)
            .Where(p => p.Invoice.OrganizationId == organizationId)
            .OrderByDescending(p => p.PaymentDate).ToListAsync(cancellationToken);
        var subscription = await _context.OrganizationSubscriptions.Include(s => s.Plan)
            .Where(s => s.OrganizationId == organizationId)
            .OrderByDescending(s => s.CreatedAt).FirstOrDefaultAsync(cancellationToken);
        var pendingPlan = await _context.PendingPlanChanges.Include(p => p.RequestedPlan)
            .Where(p => p.OrganizationId == organizationId &&
                        (p.Status == "PlanSelected" || p.Status == "PendingPayment"))
            .OrderByDescending(p => p.CreatedAt).FirstOrDefaultAsync(cancellationToken);
        var hasActiveAddOns = await _context.OrganizationAddOnSubscriptions.AnyAsync(s =>
            s.OrganizationId == organizationId &&
            (s.Status == AddOnStatus.Active || s.Status == AddOnStatus.Trial ||
             s.Status == AddOnStatus.Grace || s.Status == AddOnStatus.PastDue) &&
            !s.CancelAtPeriodEnd, cancellationToken);

        return View("~/Views/Organization/Plan/Index.cshtml", new OrganizationPortalViewModel
        {
            Organization = organization,
            Invoices = invoices,
            Payments = payments,
            CurrentSubscription = subscription,
            PendingPlan = pendingPlan,
            HasActiveAddOns = hasActiveAddOns,
            HasStripePlanSubscription = !string.IsNullOrWhiteSpace(subscription?.StripeSubscriptionId)
        });
    }

    private async Task<int?> GetOrganizationIdAsync(CancellationToken cancellationToken)
    {
        var userId = OrganizationAuthorization.GetUserId(User);
        if (userId == null) return null;
        return await _context.OrganizationAdmins.Where(a => a.UserId == userId && a.IsActive)
            .Select(a => (int?)a.OrganizationId).FirstOrDefaultAsync(cancellationToken);
    }
}
