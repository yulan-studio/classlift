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
public sealed class OrganizationDashboardController : Controller
{
    private readonly BillingDbContext _context;
    private readonly FeatureAccessService _featureAccessService;

    public OrganizationDashboardController(BillingDbContext context, FeatureAccessService featureAccessService)
    {
        _context = context;
        _featureAccessService = featureAccessService;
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
            (await _context.Planfeatures.Where(p => p.PlanId == subscription.PlanId)
                .Select(p => p.FeatureId).ToListAsync(cancellationToken)).ToHashSet();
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
                .Select(p => new FeatureAccessItem
                {
                    PlanName = p.Plan.PlanName, FeatureName = p.Feature.FeatureName,
                    FeatureKey = p.Feature.FeatureKey, Description = p.Feature.Description ?? ""
                }).ToListAsync(cancellationToken),
            EligibleAddOns = subscription == null ? new List<OrganizationAddOnAccessItem>() :
                await _context.PlanAddOnEligibilities.Include(e => e.AddOn)
                    .Where(e => e.PlanId == subscription.PlanId && e.IsEligible && e.AddOn.IsActive)
                    .OrderBy(e => e.AddOn.Name)
                    .Select(e => new OrganizationAddOnAccessItem
                    {
                        AddOnName = e.AddOn.Name, AddOnKey = e.AddOn.AddOnKey,
                        Description = e.AddOn.Description ?? "",
                        MonthlyPrice = e.AddOn.MonthlyPrice, Currency = e.AddOn.Currency,
                        Status = _context.OrganizationAddOnSubscriptions.Any(s =>
                            s.OrganizationId == organizationId.Value && s.AddOnId == e.AddOnId &&
                            (s.Status == AddOnStatus.Active || s.Status == AddOnStatus.Trial || s.Status == AddOnStatus.PastDue))
                            ? "Active" : "Eligible to purchase"
                    }).ToListAsync(cancellationToken)
        };

        return View("~/Views/Organization/Dashboard/Index.cshtml", dashboardModel);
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
