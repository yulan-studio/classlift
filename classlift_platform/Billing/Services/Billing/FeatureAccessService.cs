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

            // Settings tables are the final entitlement source. Billing owns
            // the rows and updates them when a Plan or Add-on subscription
            // changes, including payment failure and grace-period transitions.
            // This service must not repeat subscription, eligibility, invoice,
            // or grace-period checks and accidentally reject a valid setting.
            var enabledPlanFeatureKeys = await _context.OrganizationFeatureSettings
                .Where(setting => setting.OrganizationId == organizationId && setting.IsEnabled)
                .Join(
                    _context.Features,
                    setting => setting.FeatureId,
                    feature => feature.FeatureId,
                    (setting, feature) => feature.FeatureKey)
                .ToListAsync();

            var features = enabledPlanFeatureKeys.ToHashSet(StringComparer.OrdinalIgnoreCase);

            var addOnFeatures = await _context.OrganizationAddOnFeatureSettings
                .Where(setting => setting.OrganizationId == organizationId && setting.IsEnabled)
                .Join(
                    _context.Features,
                    setting => setting.FeatureId,
                    feature => feature.FeatureId,
                    (setting, feature) => feature.FeatureKey)
                .ToListAsync();

            features.UnionWith(addOnFeatures);

            // Plan metadata is informational only. It does not determine
            // whether a Feature is enabled; the settings tables above do.
            var subscription = await _context.OrganizationSubscriptions
                .Include(s => s.Plan)
                .Where(s => s.OrganizationId == organizationId)
                .OrderByDescending(s => s.CreatedAt)
                .FirstOrDefaultAsync();

            var context = new OrganizationFeatureContext
            {
                OrganizationId = organizationId,
                // The context model uses non-nullable metadata fields. A
                // missing subscription must not disable settings-based
                // entitlements, so use neutral values for metadata only.
                PlanId = subscription?.PlanId ?? 0,
                PlanName = subscription?.Plan?.PlanName ?? string.Empty,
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
