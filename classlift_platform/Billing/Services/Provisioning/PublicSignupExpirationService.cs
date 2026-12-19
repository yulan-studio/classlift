using Billing.Data;
using Microsoft.EntityFrameworkCore;

namespace Billing.Services.Provisioning;

/// <summary>
/// Expires public-signup organizations that have not received a subscription
/// within one month of creation.
/// </summary>
public sealed class PublicSignupExpirationService
{
    private readonly BillingDbContext _context;
    private readonly ILogger<PublicSignupExpirationService> _logger;

    public PublicSignupExpirationService(
        BillingDbContext context,
        ILogger<PublicSignupExpirationService> logger)
    {
        _context = context;
        _logger = logger;
    }

    public async Task DeactivateExpiredOrganizationsAsync(CancellationToken cancellationToken = default)
    {
        var now = DateTime.UtcNow;
        var cutoff = now.AddMonths(-1);

        var organizations = await _context.Organizations
            .Where(o => o.CreatedBy == "public-signup" &&
                        o.IsActive == true &&
                        o.CreatedAt <= cutoff &&
                        !o.OrganizationSubscriptions.Any())
            .ToListAsync(cancellationToken);

        if (organizations.Count == 0)
            return;

        var organizationIds = organizations.Select(o => o.OrganizationId).ToList();
        var tenants = await _context.Tenantregistries
            .Where(t => organizationIds.Contains(t.OrganizationId) && t.IsActive)
            .ToListAsync(cancellationToken);

        foreach (var organization in organizations)
        {
            organization.IsActive = false;
            organization.UpdatedAt = now;
        }

        foreach (var tenant in tenants)
        {
            tenant.IsActive = false;
            tenant.UpdatedAt = now;
        }

        await _context.SaveChangesAsync(cancellationToken);
        _logger.LogInformation("Deactivated {Count} expired public-signup organizations.", organizations.Count);
    }
}
