using Core.Contexts;
using Core.ConnectionStrings;
using Core.Interfaces;
using Core.Models;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.DependencyInjection;
using Core.Services;

namespace Core.Middleware
{
    public sealed class TenantResolutionMiddleware
    {
        private const string LocalDatabaseName = "classlift";
        private readonly RequestDelegate _next;
        private readonly ILogger<TenantResolutionMiddleware> _logger;

        public TenantResolutionMiddleware(
            RequestDelegate next,
            ILogger<TenantResolutionMiddleware> logger)
        {
            _next = next;
            _logger = logger;
        }

        public async Task InvokeAsync(
            HttpContext context,
            ITenantConnectionStringFactory connectionFactory,
            CurrentTenant currentTenant,
            OrganizationTerminologyService terminologyService,
            IFeatureService featureService,
            IOrganizationFeatureSettingsService organizationFeatureSettingsService)
        {
            var host = context.Request.Host.Host
                .Trim()
                .ToLowerInvariant();

            _logger.LogInformation("Middleware run");
                  

            // Local development should not depend on platform plan data. The
            // loopback tenant can use every feature in both views and filters.
            if (host is "localhost" or "127.0.0.1" or "::1")
            {
                currentTenant.Subdomain = "classlift";
                currentTenant.DatabaseName = LocalDatabaseName;
                currentTenant.OrganizationName = "ClassLift";
                currentTenant.ConnectionString =
                    connectionFactory.BuildConnectionString(LocalDatabaseName);
                currentTenant.TrustedPortalBaseUri = new Uri(
                    $"{context.Request.Scheme}://{context.Request.Host.Value}/");
                currentTenant.AreAllFeaturesEnabled = true;

                context.Items["CurrentTenant"] = currentTenant;
                currentTenant.Terminology = await terminologyService.GetAsync(LocalDatabaseName);

                _logger.LogInformation(
                    "Local tenant resolved. Host={Host}, Database={Database}",
                    host,
                    LocalDatabaseName);

                await _next(context);
                return;
            }

            // Platform hosts are not tenant hosts.
            if (IsPlatformHost(host))
            {
                await _next(context);
                return;
            }

            // Resolve the platform context only when a tenant host actually
            // needs a registry lookup. Local and platform requests never
            // construct BillingDbContext.
            var billingDbContext = context.RequestServices
                .GetRequiredService<BillingDbContext>();

            // 1. Try exact custom-domain match.
            var tenant = await billingDbContext.TenantRegistries
                .AsNoTracking()
                .Include(t => t.Organization)
                .FirstOrDefaultAsync(t =>
                    t.IsActive &&
                    t.CustomDomain != null &&
                    t.CustomDomain.ToLower() == host);

            // 2. Try ClassLift-managed tenant subdomain.
            if (tenant is null)
            {
                var subdomain = GetTenantSubdomain(host);

                if (!string.IsNullOrWhiteSpace(subdomain))
                {
                    tenant = await billingDbContext.TenantRegistries
                        .AsNoTracking()
                        .Include(t => t.Organization)
                        .FirstOrDefaultAsync(t =>
                            t.IsActive &&
                            t.Subdomain != null &&
                            t.Subdomain.ToLower() == subdomain);
                }
            }

            // You may choose to return 404 here for tenant-only applications.
            if (tenant is null)
            {
                // An inactive tenant must receive a useful billing/access
                // message instead of falling through to an unusable tenant
                // request. This is also used after the Platform Plan grace
                // period deactivates the tenant registry.
                var inactiveTenant = await billingDbContext.TenantRegistries
                    .AsNoTracking()
                    .FirstOrDefaultAsync(t =>
                        !t.IsActive &&
                        ((t.CustomDomain != null && t.CustomDomain.ToLower() == host) ||
                         (t.Subdomain != null &&
                          t.Subdomain.ToLower() == GetTenantSubdomain(host))),
                        context.RequestAborted);

                if (inactiveTenant is not null)
                {
                    context.Response.Redirect("/Account/OrganizationUnavailable");
                    return;
                }

                _logger.LogWarning(
                    "No active tenant was found for host {Host}",
                    host);

                await _next(context);
                return;
            }

            var tenantConnectionString = connectionFactory.BuildConnectionString(tenant.DatabaseName);

            currentTenant.OrganizationId = tenant.OrganizationId;
            currentTenant.OrganizationName = tenant.Organization.OrganizationName;
            currentTenant.Subdomain = tenant.Subdomain;
            currentTenant.DatabaseName = tenant.DatabaseName;
            currentTenant.ConnectionString = tenantConnectionString;
            currentTenant.TrustedPortalBaseUri = new Uri($"https://{host}/");

            // Resolve entitlements once per request and expose them through
            // CurrentTenant so controllers and Razor views do not query the
            // platform database independently.
            var tenantFeatures = await featureService.GetFeaturesAsync(
                tenant.OrganizationId,
                context.RequestAborted);

            currentTenant.PlanId = tenantFeatures.PlanId;
            currentTenant.PlanName = tenantFeatures.PlanName;
            var enabledFeatures = new HashSet<string>(
                tenantFeatures.EnabledFeatures,
                StringComparer.OrdinalIgnoreCase);

            try
            {
                var organizationSettings = await organizationFeatureSettingsService.GetAsync(
                    context.RequestAborted);
                foreach (var setting in organizationSettings)
                {
                    if (setting.IsEnabled)
                        enabledFeatures.Add(setting.FeatureKey);
                    else
                        enabledFeatures.Remove(setting.FeatureKey);
                }
            }
            catch (Exception exception)
            {
                _logger.LogWarning(
                    exception,
                    "Organization feature settings could not be loaded for organization {OrganizationId}; using plan features.",
                    tenant.OrganizationId);
            }

            currentTenant.EnabledFeatures = enabledFeatures;

            _logger.LogInformation("tenant was found for host {Host}", host);
            // Optional backward compatibility for existing code.
            context.Items["CurrentTenant"] = currentTenant;
            currentTenant.Terminology = await terminologyService.GetAsync(tenant.DatabaseName);

            _logger.LogInformation(
                "Tenant resolved. Host={Host}, Subdomain={Subdomain}, Database={Database}",
                host,
                tenant.Subdomain,
                tenant.DatabaseName);

           

            await _next(context);
        }

        private static bool IsPlatformHost(string host)
        {
            return host is
                "classlift.ca" or
                "www.classlift.ca" or
                "dev.classlift.ca" or
                "staging.classlift.ca" or
                "platform.classlift.ca" or
                "dev.platform.classlift.ca" or
                "staging.platform.classlift.ca";
        }

        private static string? GetTenantSubdomain(string host)
        {
            string[] suffixes =
            {
                ".dev.classlift.ca",
                ".staging.classlift.ca",
                ".classlift.ca"
            };

            foreach (var suffix in suffixes)
            {
                if (!host.EndsWith(
                        suffix,
                        StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                var subdomain = host[..^suffix.Length];

                // Reject malformed values such as:
                // school.region.dev.classlift.ca
                if (string.IsNullOrWhiteSpace(subdomain) ||
                    subdomain.Contains('.'))
                {
                    return null;
                }

                return subdomain;
            }

            return null;
        }
    }
}
