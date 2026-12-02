using Billing.Configuration;
using Billing.Constants;
using Billing.Data;
using Billing.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Billing.Services.Integrations;
using Billing.Services.Billing;
using PlatformInvoiceService = Billing.Services.Billing.InvoiceService;
using QRCoder;
using Stripe;

namespace Billing.Controllers;

[Authorize(Policy = OrganizationAuthorization.Policy)]
[Route("organization")]
public sealed class OrganizationPortalController : Controller
{
    private readonly BillingDbContext _context;
    private readonly StripeService _stripe;
    private readonly PlatformInvoiceService _invoices;
    private readonly OrganizationService _organizationService;
    private readonly FeatureAccessService _featureAccessService;

    public OrganizationPortalController(BillingDbContext context, StripeService stripe, PlatformInvoiceService invoices, OrganizationService organizationService, FeatureAccessService featureAccessService)
    { _context = context; _stripe = stripe; _invoices = invoices; _organizationService = organizationService; _featureAccessService = featureAccessService; }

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
            // Business validation failures should return to the billing page
            // with a readable message instead of becoming an error page.
            TempData["Error"] = ex.Message;
        }
        return RedirectToAction(nameof(Index));
    }

    /// <summary>
    /// 机构管理员取消一个 Add-on，并安排在当前 Stripe 计费周期结束时生效。
    /// </summary>
    [HttpPost("addons/{subscriptionId:int}/cancel")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> CancelAddOn(
        int subscriptionId,
        CancellationToken cancellationToken)
    {
        var organizationId = await GetOrganizationIdAsync(cancellationToken);
        if (organizationId == null) return Forbid();

        try
        {
            // 只安排当前 Add-on 在周期结束时取消，不影响 Plan 或其他 Add-on；
            // 最终本地取消状态由 Stripe Webhook 确认。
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

        return RedirectToAction(nameof(Index));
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
            .Where(s => s.OrganizationId == organizationId && (s.Status == SubscriptionStatus.Active || s.Status == SubscriptionStatus.Trial))
            .OrderByDescending(s => s.CreatedAt).FirstOrDefaultAsync(cancellationToken);
        var coachCount = await _invoices.GetCoachCountAsync(organizationId.Value);
        var pending = await _context.PendingPlanChanges.Include(p => p.RequestedPlan)
            .Where(p => p.OrganizationId == organizationId &&
                        (p.Status == "PendingPayment" || p.Status == "PlanSelected"))
            .OrderByDescending(p => p.CreatedAt).FirstOrDefaultAsync(cancellationToken);
        return View("~/Views/Organization/ChangePlan/Index.cshtml", new OrganizationPlanViewModel
        {
            Organization = organization,
            CurrentSubscription = current,
            Plans = await _context.Subscriptionplans.Where(p => p.IsActive).OrderBy(p => p.PricePerCoach).ToListAsync(cancellationToken),
            CoachCount = coachCount,
            PendingChange = pending
        });
    }

    [HttpGet("dashboard")]
    public async Task<IActionResult> Dashboard(CancellationToken cancellationToken)
    {
        var organizationId = await GetOrganizationIdAsync(cancellationToken);
        if (organizationId == null) return Forbid();

        var organization = await _context.Organizations.AsNoTracking()
            .SingleOrDefaultAsync(o => o.OrganizationId == organizationId, cancellationToken);
        if (organization == null) return NotFound();

        var featureContext = await _featureAccessService.GetFeatureContextAsync(organizationId.Value);
        var subscription = await _context.OrganizationSubscriptions
            .Include(s => s.Plan)
            .Where(s => s.OrganizationId == organizationId &&
                        (s.Status == SubscriptionStatus.Active || s.Status == SubscriptionStatus.Trial))
            .OrderByDescending(s => s.CreatedAt)
            .FirstOrDefaultAsync(cancellationToken);
        var allFeatures = await _context.Features.OrderBy(f => f.FeatureName).ToListAsync(cancellationToken);
        var planFeatureIds = subscription == null ? new HashSet<int>() :
            (await _context.Planfeatures.Where(p => p.PlanId == subscription.PlanId).Select(p => p.FeatureId).ToListAsync(cancellationToken)).ToHashSet();
        var settings = await _context.OrganizationFeatureSettings
            .Where(s => s.OrganizationId == organizationId.Value)
            .ToDictionaryAsync(s => s.FeatureId, s => s.IsEnabled, cancellationToken);

        var dashboardModel = new FeatureAccessAdminViewModel
        {
            OrganizationName = organization.OrganizationName,
            PlanName = featureContext?.PlanName ?? "No active subscription",
            IncludedFeatures = allFeatures.Where(f => planFeatureIds.Contains(f.FeatureId)).Select(f => new FeatureAccessItem
            {
                FeatureName = f.FeatureName, FeatureKey = f.FeatureKey,
                Description = f.Description ?? "",
                IsOrganizationConfigurable = f.IsOrganizationConfigurable,
                IsEnabled = !f.IsOrganizationConfigurable || !settings.TryGetValue(f.FeatureId, out var enabled) || enabled
            }).ToList(),
            ExcludedFeatures = await _context.Planfeatures.Include(p => p.Plan).Include(p => p.Feature)
                .Where(p => !planFeatureIds.Contains(p.FeatureId))
                .OrderBy(p => p.Plan.PricePerCoach).ThenBy(p => p.Plan.PlanName).ThenBy(p => p.Feature.FeatureName)
                .Select(p => new FeatureAccessItem { PlanName = p.Plan.PlanName, FeatureName = p.Feature.FeatureName, FeatureKey = p.Feature.FeatureKey, Description = p.Feature.Description ?? "" })
                .ToListAsync(cancellationToken),
            EligibleAddOns = subscription == null ? new List<OrganizationAddOnAccessItem>() :
                await _context.PlanAddOnEligibilities.Include(e => e.AddOn)
                    .Where(e => e.PlanId == subscription.PlanId && e.IsEligible && e.AddOn.IsActive)
                    .OrderBy(e => e.AddOn.Name)
                    .Select(e => new OrganizationAddOnAccessItem
                    {
                        AddOnName = e.AddOn.Name, AddOnKey = e.AddOn.AddOnKey,
                        Description = e.AddOn.Description ?? "",
                        MonthlyPrice = e.AddOn.MonthlyPrice, Currency = e.AddOn.Currency,
                        Status = _context.OrganizationAddOnSubscriptions.Any(s => s.OrganizationId == organizationId.Value && s.AddOnId == e.AddOnId &&
                            (s.Status == AddOnStatus.Active || s.Status == AddOnStatus.Trial || s.Status == AddOnStatus.PastDue)) ? "Active" : "Eligible to purchase"
                    }).ToListAsync(cancellationToken)
        };

        return View("~/Views/Organization/Dashboard/Index.cshtml", dashboardModel);
    }

    [HttpGet("payment")]
    public IActionResult Payment(string? payment)
    {
        ViewData["PaymentStatus"] = payment;
        return View("~/Views/Organization/Payment/Index.cshtml");
    }

    [HttpPost("change-plan/checkout")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> PlanCheckout(int planId, CancellationToken cancellationToken)
    {
        var organizationId = await GetOrganizationIdAsync(cancellationToken);
        if (organizationId == null) return Forbid();
        try
        {
            var currentSubscription = await _context.OrganizationSubscriptions
                .Where(s => s.OrganizationId == organizationId &&
                            (s.Status == SubscriptionStatus.Active || s.Status == SubscriptionStatus.Trial))
                .OrderByDescending(s => s.CreatedAt)
                .FirstOrDefaultAsync(cancellationToken);
            if (currentSubscription?.CancelAtPeriodEnd == true)
            {
                TempData["Error"] = "Plan changes are unavailable because cancellation has already been scheduled for the end of the current billing period.";
                return RedirectToAction(nameof(Plan));
            }
            if (currentSubscription != null && !string.IsNullOrWhiteSpace(currentSubscription.StripeSubscriptionId))
            {
                // Existing Stripe subscription: update it in place so Stripe
                // preserves the billing cycle and calculates proration.
                // This path must not create a second subscription.
                var coachCount = Math.Max(1, await _invoices.GetCoachCountAsync(organizationId.Value));
                await _stripe.ChangePlanSubscriptionAsync(
                    currentSubscription, planId, coachCount, cancellationToken);
                TempData["Success"] = "Plan changed successfully. Stripe applied the prorated adjustment.";
                return RedirectToAction(nameof(Plan));
            }

            // Initial purchase or legacy local subscription without a Stripe
            // ID: use the original Checkout flow. The subscription is created
            // and the local record is finalized by Stripe webhooks.
            var url = await _stripe.CreatePlanCheckoutSessionAsync(
                organizationId.Value,
                planId,
                cancellationToken: cancellationToken);
            return Redirect(url);
        }
        catch (InvalidOperationException ex)
        {
            TempData["Error"] = ex.Message;
            return RedirectToAction(nameof(Plan));
        }
        catch (StripeException)
        {
            TempData["Error"] = "Stripe could not create the Plan payment session. Please try again.";
            return RedirectToAction(nameof(Plan));
        }
    }

    [HttpPost("change-plan/pending-payment")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ResumePendingPlanPayment(CancellationToken cancellationToken)
    {
        var organizationId = await GetOrganizationIdAsync(cancellationToken);
        if (organizationId == null) return Forbid();
        var pending = await _context.PendingPlanChanges
            .Where(p => p.OrganizationId == organizationId && p.Status == "PendingPayment")
            .OrderByDescending(p => p.CreatedAt)
            .FirstOrDefaultAsync(cancellationToken);
        if (pending == null || string.IsNullOrWhiteSpace(pending.StripeCheckoutSessionId))
        {
            TempData["Error"] = "The pending Plan payment could not be found.";
            return RedirectToAction(nameof(Plan));
        }

        string? checkoutUrl;
        try
        {
            checkoutUrl = await _stripe.GetCheckoutUrlAsync(pending.StripeCheckoutSessionId, cancellationToken);
        }
        catch (StripeException)
        {
            checkoutUrl = null;
        }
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
        if (pendingChanges.Count > 0)
        {
            var now = DateTime.UtcNow;
            foreach (var pending in pendingChanges)
            {
                pending.Status = "Cancelled";
                pending.ExpiresAt ??= now;
            }
            await _context.SaveChangesAsync(cancellationToken);
        }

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

    [HttpGet("plan")]
    public async Task<IActionResult> Index(CancellationToken cancellationToken)
    {
        var userId = OrganizationAuthorization.GetUserId(User);
        if (userId == null) return Forbid();

        var organizationIds = await _context.OrganizationAdmins
            .Where(a => a.UserId == userId && a.IsActive)
            .Select(a => a.OrganizationId)
            .ToListAsync(cancellationToken);

        if (organizationIds.Count == 0)
            return Forbid();

        // A billing admin may currently be assigned to one organization. If the
        // model later supports multiple organizations, add an explicit selector.
        var organizationId = organizationIds[0];
        var organization = await _context.Organizations
            .Include(o => o.CurrentPlan)
            .FirstOrDefaultAsync(o => o.OrganizationId == organizationId, cancellationToken);
        if (organization == null) return NotFound();

        var invoices = await _context.Invoices
            .Include(i => i.Plan)
            .Where(i => i.OrganizationId == organizationId)
            .OrderByDescending(i => i.GeneratedAt)
            .ToListAsync(cancellationToken);

        var payments = await _context.Payments
            .Include(p => p.Invoice)
            .Where(p => p.Invoice.OrganizationId == organizationId)
            .OrderByDescending(p => p.PaymentDate)
            .ToListAsync(cancellationToken);

        var addOnInvoices = await _context.AddOnInvoices
            .Include(i => i.AddOn)
            .Where(i => i.OrganizationId == organizationId)
            .OrderByDescending(i => i.CreatedAt)
            .ToListAsync(cancellationToken);

        var subscription = await _context.OrganizationSubscriptions
            .Include(s => s.Plan)
            .Where(s => s.OrganizationId == organizationId)
            .OrderByDescending(s => s.CreatedAt)
            .FirstOrDefaultAsync(cancellationToken);

        var pendingPlan = await _context.PendingPlanChanges
            .Include(p => p.RequestedPlan)
            .Where(p => p.OrganizationId == organizationId &&
                        (p.Status == "PlanSelected" || p.Status == "PendingPayment"))
            .OrderByDescending(p => p.CreatedAt)
            .FirstOrDefaultAsync(cancellationToken);

        var addOns = await _context.AddOns
            .AsNoTracking()
            .Where(a => a.IsActive)
            .Select(a => new
            {
                AddOn = a,
                IsEligible = subscription != null && _context.PlanAddOnEligibilities.Any(e =>
                    e.PlanId == subscription.PlanId && e.AddOnId == a.AddOnId && e.IsEligible),
                IsActive = _context.OrganizationAddOnSubscriptions.Any(s =>
                    s.OrganizationId == organizationId && s.AddOnId == a.AddOnId &&
                    s.Status == AddOnStatus.Active)
            })
            .ToListAsync(cancellationToken);

        var activeAddOnSubscriptions = await _context.OrganizationAddOnSubscriptions
            .Where(s => s.OrganizationId == organizationId &&
                        (s.Status == AddOnStatus.Active || s.Status == AddOnStatus.Trial || s.Status == AddOnStatus.PastDue))
            .ToDictionaryAsync(s => s.AddOnId, cancellationToken);

        // A plan may be cancelled at period end only after every subscribed
        // add-on is also cancelled at period end (or is no longer active).
        var hasActiveAddOns = await _context.OrganizationAddOnSubscriptions
            .AnyAsync(s => s.OrganizationId == organizationId &&
                           (s.Status == AddOnStatus.Active ||
                            s.Status == AddOnStatus.Trial ||
                            s.Status == AddOnStatus.Grace ||
                            s.Status == AddOnStatus.PastDue) &&
                           !s.CancelAtPeriodEnd, cancellationToken);

        return View("~/Views/Organization/Plan/Index.cshtml", new OrganizationPortalViewModel
        {
            Organization = organization,
            Invoices = invoices,
            Payments = payments,
            AddOnInvoices = addOnInvoices,
            CurrentSubscription = subscription,
            PendingPlan = pendingPlan,
            HasActiveAddOns = hasActiveAddOns,
            HasStripePlanSubscription = !string.IsNullOrWhiteSpace(subscription?.StripeSubscriptionId),
            AddOns = addOns
                .Where(item => item.IsEligible || activeAddOnSubscriptions.ContainsKey(item.AddOn.AddOnId))
                .Select(item => new OrganizationAddOnViewModel
            {
                SubscriptionId = activeAddOnSubscriptions.TryGetValue(item.AddOn.AddOnId, out var addOnSubscription)
                    ? addOnSubscription.OrganizationAddOnSubscriptionId
                    : null,
                AddOnKey = item.AddOn.AddOnKey,
                Name = item.AddOn.Name,
                Status = activeAddOnSubscriptions.TryGetValue(item.AddOn.AddOnId, out addOnSubscription)
                    ? addOnSubscription.Status
                    : "Not purchased",
                IsEligible = item.IsEligible,
                CancelAtPeriodEnd = addOnSubscription?.CancelAtPeriodEnd == true,
                CurrentPeriodEnd = addOnSubscription?.CurrentPeriodEnd,
                ManagementUrl = item.AddOn.AddOnKey == FeatureKeys.ActivityManagement
                    ? "/organization/addons/activity-management"
                    : "/organization/plan"
            }).ToList()
        });
    }

    [HttpGet("addons")]
    public async Task<IActionResult> AddOns(CancellationToken cancellationToken)
    {
        var organizationId = await GetOrganizationIdAsync(cancellationToken);
        if (organizationId == null) return Forbid();

        var organization = await _context.Organizations
            .Include(o => o.CurrentPlan)
            .FirstOrDefaultAsync(o => o.OrganizationId == organizationId, cancellationToken);
        if (organization == null) return NotFound();

        var subscription = await _context.OrganizationSubscriptions
            .Include(s => s.Plan)
            .Where(s => s.OrganizationId == organizationId)
            .OrderByDescending(s => s.CreatedAt)
            .FirstOrDefaultAsync(cancellationToken);

        var addOnInvoices = await _context.AddOnInvoices
            .Include(i => i.AddOn)
            .Where(i => i.OrganizationId == organizationId)
            .OrderByDescending(i => i.CreatedAt)
            .ToListAsync(cancellationToken);

        var addOns = await _context.AddOns
            .AsNoTracking()
            .Where(a => a.IsActive)
            .Select(a => new
            {
                AddOn = a,
                IsEligible = subscription != null && _context.PlanAddOnEligibilities.Any(e =>
                    e.PlanId == subscription.PlanId && e.AddOnId == a.AddOnId && e.IsEligible),
                IsActive = _context.OrganizationAddOnSubscriptions.Any(s =>
                    s.OrganizationId == organizationId && s.AddOnId == a.AddOnId &&
                    s.Status == AddOnStatus.Active)
            })
            .ToListAsync(cancellationToken);

        var activeAddOnSubscriptions = await _context.OrganizationAddOnSubscriptions
            .Where(s => s.OrganizationId == organizationId &&
                        (s.Status == AddOnStatus.Active || s.Status == AddOnStatus.Trial || s.Status == AddOnStatus.PastDue))
            .ToDictionaryAsync(s => s.AddOnId, cancellationToken);

        var cancelledAddOnSubscriptions = await _context.OrganizationAddOnSubscriptions
            .Include(s => s.AddOn)
            .Where(s => s.OrganizationId == organizationId && s.Status == AddOnStatus.Active && s.CancelAtPeriodEnd)
            .ToListAsync(cancellationToken);

        return View("~/Views/Organization/AddOns/Index.cshtml", new OrganizationAddOnsViewModel
        {
            Organization = organization,
            AddOnInvoices = addOnInvoices,
            AddOns = addOns
                .Where(item => item.IsEligible || activeAddOnSubscriptions.ContainsKey(item.AddOn.AddOnId))
                .Select(item => new OrganizationAddOnViewModel
                {
                    SubscriptionId = activeAddOnSubscriptions.TryGetValue(item.AddOn.AddOnId, out var addOnSubscription)
                        ? addOnSubscription.OrganizationAddOnSubscriptionId : null,
                    AddOnKey = item.AddOn.AddOnKey,
                    Name = item.AddOn.Name,
                    Status = activeAddOnSubscriptions.TryGetValue(item.AddOn.AddOnId, out addOnSubscription)
                        ? addOnSubscription.Status
                        : "Not purchased",
                    IsEligible = item.IsEligible,
                    CancelAtPeriodEnd = activeAddOnSubscriptions.TryGetValue(item.AddOn.AddOnId, out addOnSubscription) && addOnSubscription.CancelAtPeriodEnd,
                    CurrentPeriodEnd = addOnSubscription?.CurrentPeriodEnd,
                    ManagementUrl = item.AddOn.AddOnKey == FeatureKeys.ActivityManagement
                        ? "/organization/addons/activity-management" : "/organization/plan"
                }).ToList(),
            CancelledAddOns = cancelledAddOnSubscriptions.Select(subscription => new OrganizationAddOnViewModel
            {
                AddOnKey = subscription.AddOn.AddOnKey,
                Name = subscription.AddOn.Name,
                Status = subscription.Status,
                CancelAtPeriodEnd = true,
                CurrentPeriodEnd = subscription.CurrentPeriodEnd,
                ManagementUrl = subscription.AddOn.AddOnKey == FeatureKeys.ActivityManagement
                    ? "/organization/addons/activity-management" : "/organization/plan"
            }).ToList()
        });
    }

    [HttpGet("invoice/{id:int}")]
    public async Task<IActionResult> Invoice(int id, CancellationToken cancellationToken)
    {
        var invoice = await _context.Invoices
            .Include(i => i.Plan)
            .Include(i => i.Payments)
            .FirstOrDefaultAsync(i => i.InvoiceId == id, cancellationToken);
        if (invoice == null) return NotFound();

        if (!await OrganizationAuthorization.HasAccessAsync(
                _context, User, invoice.OrganizationId, cancellationToken))
            return Forbid();

        return View("~/Views/Organization/Invoice/Index.cshtml", invoice);
    }

    [HttpPost("invoice/{id:int}/pay")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> PayInvoice(int id, CancellationToken cancellationToken)
    {
        var invoice = await _context.Invoices.FirstOrDefaultAsync(i => i.InvoiceId == id, cancellationToken);
        if (invoice == null) return NotFound();
        if (!await OrganizationAuthorization.HasAccessAsync(_context, User, invoice.OrganizationId, cancellationToken)) return Forbid();

        try
        {
            var checkoutUrl = await _stripe.CreatePlanInvoiceCheckoutSessionAsync(invoice, cancellationToken);
            return Redirect(checkoutUrl);
        }
        catch (InvalidOperationException ex)
        {
            TempData["Error"] = ex.Message;
        }
        catch (StripeException)
        {
            TempData["Error"] = "Stripe could not create the payment session. Please try again or contact support.";
        }

        return RedirectToAction(nameof(Invoice), new { id });
    }

}
