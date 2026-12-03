using Billing.Constants;
using Billing.Data;
using Billing.Models;
using Billing.ViewModels;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace Billing.Services.Billing
{
    /*
     未来主系统：

    var context =  await _featureAccessService.GetFeatureContextAsync(organizationId);

   然后：

    if (context.Features.Contains(FeatureKeys.AiEnhancements)))
    {
        // allow AI
    }
     */
    public class FeatureAccessService
    {
        private readonly BillingDbContext _context;
        private readonly IMemoryCache _cache;
        

        public FeatureAccessService(BillingDbContext context, IMemoryCache cache)
        {
            _context = context;
            _cache = cache;
        }

        public async Task<OrganizationFeatureContext?> GetFeatureContextAsync(int organizationId)
        {
            var cacheKey = $"feature-context-{organizationId}";

            if (_cache.TryGetValue(cacheKey, out OrganizationFeatureContext? cachedContext))
            {
                return cachedContext;
            }

            var now = DateTime.UtcNow;

            // Plan access follows the same entitlement rule as Add-on access:
            // Active and Trial subscriptions are usable immediately. A
            // PastDue subscription remains usable only until the 14-day grace
            // period on its overdue invoice ends. After that point the
            // subscription is not a valid source of Plan Features, even if a
            // later manual cancellation has not yet been performed.
            var subscription =
                await _context.OrganizationSubscriptions
                    .Include(s => s.Plan)
                    .FirstOrDefaultAsync(s =>
                        s.OrganizationId == organizationId &&
                        (s.Status == SubscriptionStatus.Active ||
                         s.Status == SubscriptionStatus.Trial ||
                         (s.Status == SubscriptionStatus.PastDue &&
                          _context.Invoices.Any(invoice =>
                              invoice.OrganizationSubscriptionId ==
                                  s.OrganizationSubscriptionId &&
                              invoice.GracePeriodEndDate.HasValue &&
                              invoice.GracePeriodEndDate > now))));

            if (subscription == null)
                return null;

            var planFeatures =
                await _context.Planfeatures
                    .Include(pf => pf.Feature)
                    .Where(pf => pf.PlanId == subscription.PlanId)
                    .Select(pf => new { pf.FeatureId, pf.Feature.FeatureKey, pf.Feature.IsOrganizationConfigurable })
                    .Distinct()
                    .ToListAsync();

            var featureIds = planFeatures.Select(f => f.FeatureId).ToList();
            var settings = await _context.OrganizationFeatureSettings
                .Where(s => s.OrganizationId == organizationId && featureIds.Contains(s.FeatureId))
                .ToDictionaryAsync(s => s.FeatureId, s => s.IsEnabled);

            var features = planFeatures
                .Where(f => !f.IsOrganizationConfigurable || !settings.TryGetValue(f.FeatureId, out var enabled) || enabled)
                .Select(f => f.FeatureKey)
                .ToHashSet();

            // Add-on Features are resolved generically. An Add-on Feature is
            // enabled only when its Platform-owned organization setting is
            // enabled and the organization has a usable subscription for an
            // Add-on that maps to that Feature and is eligible for the plan.
            // No individual Add-on key belongs in this access mechanism.
            // Each Add-on maps to its Feature through addons.FeatureID. Keep
            // this lookup generic so adding a new Add-on does not require a
            // new hard-coded FeatureKey branch in this service.
            var addOnFeatures = await _context.AddOns
                .Where(addOn => addOn.IsActive)
                .Select(addOn => new
                {
                    addOn.AddOnId,
                    addOn.FeatureId,
                    addOn.Feature.FeatureKey
                })
                .ToListAsync();

            var addOnFeatureIds = addOnFeatures
                .Select(addOn => addOn.FeatureId)
                .ToHashSet();

            // Add-on Feature Settings are Platform-owned entitlement records.
            // They are not organization-admin switches and must be created or
            // disabled by Billing when the related subscription changes.
            var enabledAddOnFeatureIds = await _context.OrganizationAddOnFeatureSettings
                .Where(setting => setting.OrganizationId == organizationId &&
                                  setting.IsEnabled &&
                                  addOnFeatureIds.Contains(setting.FeatureId))
                .Select(setting => setting.FeatureId)
                .ToListAsync();

            // A setting alone cannot grant access. The organization must also
            // have a subscription for an Add-on that is eligible for the
            // current Plan. Active, Trial, and Grace are usable states. A
            // PastDue subscription is usable only until its latest failed
            // invoice's 14-day GracePeriodEndDate.
            var usableAddOnFeatureIds = await _context.OrganizationAddOnSubscriptions
                .Where(addOnSubscription =>
                    addOnSubscription.OrganizationId == organizationId &&
                    addOnSubscription.AddOn.IsActive &&
                    addOnSubscription.AddOn.PlanEligibilities.Any(eligibility =>
                        eligibility.PlanId == subscription.PlanId &&
                        eligibility.IsEligible) &&
                    (addOnSubscription.Status == AddOnStatus.Active ||
                     addOnSubscription.Status == AddOnStatus.Trial ||
                     addOnSubscription.Status == AddOnStatus.Grace ||
                     (addOnSubscription.Status == AddOnStatus.PastDue &&
                      _context.AddOnInvoices.Any(invoice =>
                          invoice.OrganizationAddOnSubscriptionId ==
                              addOnSubscription.OrganizationAddOnSubscriptionId &&
                          invoice.GracePeriodEndDate.HasValue &&
                          invoice.GracePeriodEndDate > now))))
                .Select(addOnSubscription => addOnSubscription.AddOn.FeatureId)
                .Distinct()
                .ToListAsync();

            // A Feature is enabled only when both the Platform entitlement
            // setting and the currently usable subscription are present.
            var enabledAddOnFeatures = addOnFeatures
                .Where(addOn => enabledAddOnFeatureIds.Contains(addOn.FeatureId) &&
                                usableAddOnFeatureIds.Contains(addOn.FeatureId))
                .Select(addOn => addOn.FeatureKey)
                .ToHashSet();

            // Remove all Add-on Features from the plan-derived set first. This
            // prevents an incorrectly seeded PlanFeature from granting an
            // Add-on Feature without a valid Add-on entitlement.
            features.ExceptWith(addOnFeatures.Select(addOn => addOn.FeatureKey));
            features.UnionWith(enabledAddOnFeatures);

            var context = new OrganizationFeatureContext
            {
                OrganizationId = organizationId,
                PlanId = subscription.PlanId,
                PlanName = subscription.Plan.PlanName,
                Features = features
            };

            _cache.Set(
                cacheKey,
                context,
                TimeSpan.FromMinutes(10)
            );

            return context;

        }


        public async Task<bool> HasFeatureAsync(
            int organizationId,
            string featureKey)
        {
            var context = await GetFeatureContextAsync(organizationId);

            if (context == null)
                return false;

            return context.Features.Contains(featureKey);
        }


        //when plans change, clear cache for that organization.
        public void ClearFeatureCache(int organizationId)
        {
            var cacheKey = $"feature-context-{organizationId}";
            _cache.Remove(cacheKey);
        }
    }
}
