using System.Net.Http.Json;
using Core.Interfaces;
using Core.Models;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace Core.Services;

/// <summary>
/// Loads final Feature entitlements from Platform. Management does not read
/// Platform Billing tables directly.
/// </summary>
public sealed class FeatureService : IFeatureService
{
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly IConfiguration _configuration;
    private readonly ILogger<FeatureService> _logger;

    public FeatureService(IHttpClientFactory httpClientFactory, IConfiguration configuration, ILogger<FeatureService> logger)
    {
        _httpClientFactory = httpClientFactory;
        _configuration = configuration;
        _logger = logger;
    }

    public async Task<TenantFeatures> GetFeaturesAsync(int organizationId, CancellationToken cancellationToken = default)
    {
        if (organizationId <= 0) return TenantFeatures.Empty;

        try
        {
            var client = _httpClientFactory.CreateClient("PlatformApi");
            using var request = new HttpRequestMessage(HttpMethod.Get, $"api/organizations/{organizationId}/feature-entitlements");
            var apiKey = _configuration["PlatformApi:ApiKey"];
            if (!string.IsNullOrWhiteSpace(apiKey))
                request.Headers.TryAddWithoutValidation("X-Platform-Api-Key", apiKey);

            var response = await client.SendAsync(request, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                _logger.LogWarning("Platform Feature entitlement request failed for organization {OrganizationId}. Status={StatusCode}", organizationId, (int)response.StatusCode);
                return TenantFeatures.Empty;
            }

            var entitlement = await response.Content.ReadFromJsonAsync<FeatureEntitlementsResponse>(cancellationToken: cancellationToken);
            if (entitlement == null) return TenantFeatures.Empty;

            return new TenantFeatures
            {
                PlanId = entitlement.PlanId,
                PlanName = entitlement.PlanName,
                EnabledFeatures = new HashSet<string>(entitlement.EnabledFeatures ?? [], StringComparer.OrdinalIgnoreCase)
            };
        }
        catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException)
        {
            _logger.LogWarning(exception, "Could not load Platform Feature entitlements for organization {OrganizationId}; using default-deny.", organizationId);
            return TenantFeatures.Empty;
        }
    }

    public async Task<bool> IsEnabledAsync(int organizationId, string featureKey, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(featureKey)) return false;
        var features = await GetFeaturesAsync(organizationId, cancellationToken);
        return features.EnabledFeatures.Contains(featureKey);
    }

    private sealed record FeatureEntitlementsResponse(int OrganizationId, int? PlanId, string? PlanName, IReadOnlyList<string>? EnabledFeatures);
}
