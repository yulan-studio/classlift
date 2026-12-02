using Billing.Configuration;
using Billing.Constants;
using Billing.Data;
using Billing.Services.Billing;
using Billing.Services.Integrations;
using Billing.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Stripe;
using PlatformInvoiceService = Billing.Services.Billing.InvoiceService;

namespace Billing.Controllers;

[Authorize(Policy = OrganizationAuthorization.Policy)]
[Route("organization")]
public sealed class OrganizationPlanChangeController : Controller
{
    private readonly BillingDbContext _context;
    private readonly StripeService _stripe;
    private readonly PlatformInvoiceService _invoices;
    private readonly OrganizationService _organizationService;

    public OrganizationPlanChangeController(BillingDbContext context, StripeService stripe,
        PlatformInvoiceService invoices, OrganizationService organizationService)
    {
        _context = context;
        _stripe = stripe;
        _invoices = invoices;
        _organizationService = organizationService;
    }

    [HttpPost("cancel")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> RequestCancellation(CancellationToken cancellationToken)
    {
        var organizationId = await GetOrganizationIdAsync(cancellationToken);
        if (organizationId == null) return Forbid();
        try
        {
            await _organizationService.RequestOrganizationCancellationAsync(organizationId.Value, cancellationToken);
            TempData["Success"] = "Plan cancellation scheduled for the end of the current billing period. Add-ons are managed separately.";
        }
        catch (StripeException)
        {
            TempData["Error"] = "Stripe could not schedule the cancellation. Please try again or contact support.";
        }
        catch (InvalidOperationException ex)
        {
            TempData["Error"] = ex.Message;
        }
        return Redirect("/organization/plan");
    }

    [HttpGet("change-plan")]
    public async Task<IActionResult> Plan(CancellationToken cancellationToken)
    {
        var organizationId = await GetOrganizationIdAsync(cancellationToken);
        if (organizationId == null) return Forbid();
        var organization = await _context.Organizations.Include(o => o.CurrentPlan)
            .SingleOrDefaultAsync(o => o.OrganizationId == organizationId, cancellationToken);
        if (organization == null) return NotFound();
        var current = await _context.OrganizationSubscriptions.Include(s => s.Plan)
            .Where(s => s.OrganizationId == organizationId &&
                        (s.Status == SubscriptionStatus.Active || s.Status == SubscriptionStatus.Trial))
            .OrderByDescending(s => s.CreatedAt).FirstOrDefaultAsync(cancellationToken);
        var pending = await _context.PendingPlanChanges.Include(p => p.RequestedPlan)
            .Where(p => p.OrganizationId == organizationId &&
                        (p.Status == "PendingPayment" || p.Status == "PlanSelected"))
            .OrderByDescending(p => p.CreatedAt).FirstOrDefaultAsync(cancellationToken);
        return View("~/Views/Organization/ChangePlan/Index.cshtml", new OrganizationPlanViewModel
        {
            Organization = organization, CurrentSubscription = current,
            Plans = await _context.Subscriptionplans.Where(p => p.IsActive)
                .OrderBy(p => p.PricePerCoach).ToListAsync(cancellationToken),
            CoachCount = await _invoices.GetCoachCountAsync(organizationId.Value),
            PendingChange = pending
        });
    }

    [HttpPost("change-plan/checkout")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> PlanCheckout(int planId, CancellationToken cancellationToken)
    {
        var organizationId = await GetOrganizationIdAsync(cancellationToken);
        if (organizationId == null) return Forbid();
        try
        {
            var current = await _context.OrganizationSubscriptions
                .Where(s => s.OrganizationId == organizationId &&
                            (s.Status == SubscriptionStatus.Active || s.Status == SubscriptionStatus.Trial))
                .OrderByDescending(s => s.CreatedAt).FirstOrDefaultAsync(cancellationToken);
            if (current?.CancelAtPeriodEnd == true)
            {
                TempData["Error"] = "Plan changes are unavailable because cancellation has already been scheduled for the end of the current billing period.";
                return RedirectToAction(nameof(Plan));
            }
            if (current != null && !string.IsNullOrWhiteSpace(current.StripeSubscriptionId))
            {
                await _stripe.ChangePlanSubscriptionAsync(current, planId,
                    Math.Max(1, await _invoices.GetCoachCountAsync(organizationId.Value)), cancellationToken);
                TempData["Success"] = "Plan changed successfully. Stripe applied the prorated adjustment.";
                return RedirectToAction(nameof(Plan));
            }
            return Redirect(await _stripe.CreatePlanCheckoutSessionAsync(organizationId.Value, planId,
                cancellationToken: cancellationToken));
        }
        catch (InvalidOperationException ex)
        {
            TempData["Error"] = ex.Message;
        }
        catch (StripeException)
        {
            TempData["Error"] = "Stripe could not create the Plan payment session. Please try again.";
        }
        return RedirectToAction(nameof(Plan));
    }

    [HttpPost("change-plan/pending-payment")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ResumePendingPlanPayment(CancellationToken cancellationToken)
    {
        var organizationId = await GetOrganizationIdAsync(cancellationToken);
        if (organizationId == null) return Forbid();
        var pending = await _context.PendingPlanChanges
            .Where(p => p.OrganizationId == organizationId && p.Status == "PendingPayment")
            .OrderByDescending(p => p.CreatedAt).FirstOrDefaultAsync(cancellationToken);
        if (pending == null || string.IsNullOrWhiteSpace(pending.StripeCheckoutSessionId))
        {
            TempData["Error"] = "The pending Plan payment could not be found.";
            return RedirectToAction(nameof(Plan));
        }
        string? checkoutUrl;
        try { checkoutUrl = await _stripe.GetCheckoutUrlAsync(pending.StripeCheckoutSessionId, cancellationToken); }
        catch (StripeException) { checkoutUrl = null; }
        if (string.IsNullOrWhiteSpace(checkoutUrl))
        {
            TempData["Error"] = "The pending Stripe Checkout session is no longer available. Please start a new Plan change.";
            pending.Status = "Expired";
            await _context.SaveChangesAsync(cancellationToken);
            return RedirectToAction(nameof(Plan));
        }
        return Redirect(checkoutUrl);
    }

    [HttpPost("change-plan/cancel-pending")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> CancelPendingPlanPayment(CancellationToken cancellationToken)
    {
        var organizationId = await GetOrganizationIdAsync(cancellationToken);
        if (organizationId == null) return Forbid();
        var pendingChanges = await _context.PendingPlanChanges
            .Where(p => p.OrganizationId == organizationId && p.Status == "PendingPayment")
            .ToListAsync(cancellationToken);
        var now = DateTime.UtcNow;
        foreach (var pending in pendingChanges)
        {
            pending.Status = "Cancelled";
            pending.ExpiresAt ??= now;
        }
        if (pendingChanges.Count > 0) await _context.SaveChangesAsync(cancellationToken);
        return RedirectToAction(nameof(Plan));
    }

    [HttpGet("change-plan/cancel-pending")]
    public IActionResult CancelPendingPlanPaymentLink()
    {
        TempData["Error"] = "Please use the Cancel pending payment button on the Change Plan page.";
        return RedirectToAction(nameof(Plan));
    }

    private async Task<int?> GetOrganizationIdAsync(CancellationToken cancellationToken)
    {
        var userId = OrganizationAuthorization.GetUserId(User);
        if (userId == null) return null;
        return await _context.OrganizationAdmins.Where(a => a.UserId == userId && a.IsActive)
            .Select(a => (int?)a.OrganizationId).FirstOrDefaultAsync(cancellationToken);
    }
}
