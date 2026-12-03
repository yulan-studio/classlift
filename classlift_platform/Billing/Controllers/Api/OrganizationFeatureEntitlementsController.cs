using Billing.Configuration;
using Billing.Data;
using Billing.Services.Billing;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Billing.Controllers.Api;

/// <summary>
/// Returns the final Feature entitlement calculated by Platform. Management
/// must consume this endpoint instead of reading Billing tables directly.
/// </summary>
[ApiController]
[Route("api/organizations/{organizationId:int}/feature-entitlements")]
[AllowAnonymous]
public sealed class OrganizationFeatureEntitlementsController : ControllerBase
{
    private readonly BillingDbContext _context;
    private readonly FeatureAccessService _featureAccessService;
    private readonly IConfiguration _configuration;

    public OrganizationFeatureEntitlementsController(
        BillingDbContext context,
        FeatureAccessService featureAccessService,
        IConfiguration configuration)
    {
        _context = context;
        _featureAccessService = featureAccessService;
        _configuration = configuration;
    }

    [HttpGet]
    public async Task<ActionResult<OrganizationFeatureEntitlementsResponse>> Get(
        int organizationId,
        CancellationToken cancellationToken)
    {
        if (!await CanAccessAsync(organizationId, cancellationToken))
            return Unauthorized();

        if (!await _context.Organizations.AnyAsync(
                organization => organization.OrganizationId == organizationId &&
                                organization.IsActive == true,
                cancellationToken))
            return NotFound();

        var featureContext = await _featureAccessService
            .GetFeatureContextAsync(organizationId);

        if (featureContext == null)
            return NotFound();

        return Ok(new OrganizationFeatureEntitlementsResponse(
            featureContext.OrganizationId,
            featureContext.PlanId,
            featureContext.PlanName,
            featureContext.Features
                .OrderBy(featureKey => featureKey)
                .ToArray()));
    }

    private async Task<bool> CanAccessAsync(
        int organizationId,
        CancellationToken cancellationToken)
    {
        var configuredApiKey = _configuration["ManagementApi:ApiKey"];
        var suppliedApiKey = Request.Headers["X-Platform-Api-Key"].FirstOrDefault();

        if (!string.IsNullOrEmpty(configuredApiKey) &&
            !string.IsNullOrEmpty(suppliedApiKey) &&
            FixedTimeEquals(suppliedApiKey, configuredApiKey))
            return true;

        if (!string.IsNullOrEmpty(suppliedApiKey))
            return false;

        return User.Identity?.IsAuthenticated == true &&
               await OrganizationAuthorization.HasAccessAsync(
                   _context,
                   User,
                   organizationId,
                   cancellationToken);
    }

    private static bool FixedTimeEquals(string left, string right)
    {
        var leftBytes = Encoding.UTF8.GetBytes(left);
        var rightBytes = Encoding.UTF8.GetBytes(right);
        return leftBytes.Length == rightBytes.Length &&
               CryptographicOperations.FixedTimeEquals(leftBytes, rightBytes);
    }
}

public sealed record OrganizationFeatureEntitlementsResponse(
    int OrganizationId,
    int? PlanId,
    string? PlanName,
    IReadOnlyList<string> EnabledFeatures);
