using Billing.Data;
using Billing.Constants;
using Billing.Services.Billing;
using Billing.ViewModels;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;

namespace Billing.Controllers
{
    [Route("FeatureAccess")]
    public class FeatureAccessController : Controller
    {
        private readonly BillingDbContext _context;
        private readonly FeatureAccessService _featureAccessService;

        public FeatureAccessController(
            BillingDbContext context,
            FeatureAccessService featureAccessService)
        {
            _context = context;
            _featureAccessService = featureAccessService;
        }

        [HttpGet("")]
        public async Task<IActionResult> Index(int? organizationId)
        {
            var organizations = await _context.Organizations
                .OrderBy(o => o.OrganizationName)
                .ToListAsync();

            var model = new FeatureAccessAdminViewModel
            {
                SelectedOrganizationId = organizationId,
                Organizations = organizations.Select(o => new SelectListItem
                {
                    Value = o.OrganizationId.ToString(),
                    Text = o.OrganizationName,
                    Selected = organizationId == o.OrganizationId
                }).ToList()
            };

            if (organizationId.HasValue)
            {
                var organization = await _context.Organizations
                    .FirstOrDefaultAsync(o => o.OrganizationId == organizationId.Value);

                var featureContext = await _featureAccessService
                    .GetFeatureContextAsync(organizationId.Value);

                var allFeatures = await _context.Features
                    .OrderBy(f => f.FeatureName)
                    .ToListAsync();

                model.OrganizationName = organization?.OrganizationName;
                model.PlanName = featureContext?.PlanName ?? "No active subscription";

                var planId = featureContext?.PlanId;
                var planFeatureIds = planId.HasValue
                    ? await _context.Planfeatures
                        .Where(pf => pf.PlanId == planId.Value)
                        .Select(pf => pf.FeatureId)
                        .ToListAsync()
                    : new List<int>();
                var planFeatureIdSet = planFeatureIds.ToHashSet();
                var settings = await _context.OrganizationFeatureSettings
                    .Where(s => s.OrganizationId == organizationId.Value)
                    .ToDictionaryAsync(s => s.FeatureId, s => s.IsEnabled);

                model.Features = allFeatures.Select(f => new FeatureAccessItem
                {
                    FeatureKey = f.FeatureKey,
                    FeatureName = f.FeatureName,
                    HasAccess = featureContext?.Features.Contains(f.FeatureKey) == true,
                    IsOrganizationConfigurable = f.IsOrganizationConfigurable,
                    IsEnabled = featureContext?.Features.Contains(f.FeatureKey) == true
                }).ToList();

                model.IncludedFeatures = allFeatures
                    .Where(f => planFeatureIdSet.Contains(f.FeatureId))
                    .Select(f => new FeatureAccessItem
                    {
                        FeatureKey = f.FeatureKey,
                        FeatureName = f.FeatureName,
                        HasAccess = featureContext?.Features.Contains(f.FeatureKey) == true,
                        IsOrganizationConfigurable = f.IsOrganizationConfigurable,
                        IsEnabled = !f.IsOrganizationConfigurable || !settings.TryGetValue(f.FeatureId, out var enabled) || enabled
                    }).ToList();

                var excludedFeatureIds = allFeatures
                    .Where(f => !planFeatureIdSet.Contains(f.FeatureId))
                    .Select(f => f.FeatureId)
                    .ToHashSet();
                model.ExcludedFeatures = await _context.Planfeatures
                    .Include(pf => pf.Plan)
                    .Include(pf => pf.Feature)
                    .Where(pf => excludedFeatureIds.Contains(pf.FeatureId))
                    .OrderBy(pf => pf.Plan.PricePerCoach)
                    .ThenBy(pf => pf.Plan.PlanName)
                    .ThenBy(pf => pf.Feature.FeatureName)
                    .Select(pf => new FeatureAccessItem
                    {
                        PlanName = pf.Plan.PlanName,
                        FeatureKey = pf.Feature.FeatureKey,
                        FeatureName = pf.Feature.FeatureName,
                        HasAccess = false,
                        IsOrganizationConfigurable = pf.Feature.IsOrganizationConfigurable,
                        IsEnabled = false,
                        IncludedInPlans = new List<string> { pf.Plan.PlanName }
                    }).ToListAsync();

                model.PurchasedAddOns = await _context.OrganizationAddOnSubscriptions
                    .Include(s => s.AddOn).ThenInclude(a => a.Feature)
                    .Where(s => s.OrganizationId == organizationId.Value &&
                                (s.Status == AddOnStatus.Active || s.Status == AddOnStatus.Trial || s.Status == AddOnStatus.PastDue))
                    .OrderBy(s => s.AddOn.Name)
                    .Select(s => new OrganizationAddOnAccessItem
                    {
                        AddOnName = s.AddOn.Name,
                        Description = s.AddOn.Description ?? "",
                        AddOnKey = s.AddOn.AddOnKey,
                        FeatureName = s.AddOn.Feature.FeatureName,
                        FeatureKey = s.AddOn.Feature.FeatureKey,
                        Status = s.Status,
                        MonthlyPrice = s.MonthlyPrice,
                        Currency = s.Currency
                    }).ToListAsync();

                model.EligibleAddOns = planId.HasValue
                    ? await _context.PlanAddOnEligibilities
                        .Include(e => e.AddOn).ThenInclude(a => a.Feature)
                        .Where(e => e.PlanId == planId.Value && e.IsEligible && e.AddOn.IsActive)
                        .OrderBy(e => e.AddOn.Name)
                        .Select(e => new OrganizationAddOnAccessItem
                        {
                            AddOnName = e.AddOn.Name,
                            Description = e.AddOn.Description ?? "",
                            AddOnKey = e.AddOn.AddOnKey,
                            FeatureName = e.AddOn.Feature.FeatureName,
                            FeatureKey = e.AddOn.Feature.FeatureKey,
                            MonthlyPrice = e.AddOn.MonthlyPrice,
                            Currency = e.AddOn.Currency,
                            Status = _context.OrganizationAddOnSubscriptions.Any(s =>
                                s.OrganizationId == organizationId.Value &&
                                s.AddOnId == e.AddOnId &&
                                (s.Status == AddOnStatus.Active ||
                                 s.Status == AddOnStatus.Trial ||
                                 s.Status == AddOnStatus.PastDue))
                                ? "Active"
                                : "Eligible to purchase"
                        }).ToListAsync()
                    : new List<OrganizationAddOnAccessItem>();
            }

            return View("~/Views/FeatureAccess/Index.cshtml", model);
        }

        [HttpGet("Organization/{organizationId:int}")]
        public async Task<IActionResult> OrganizationFeatureAccess(int organizationId)
        {
            var result = await Index(organizationId);
            if (result is ViewResult viewResult)
            {
                ViewData["Title"] = "Organization Feature Access";
                return View("~/Views/FeatureAccess/OrganizationFeatureAccess.cshtml", viewResult.Model);
            }

            return result;
        }

    }
}
