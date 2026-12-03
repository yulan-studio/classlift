using Billing.Constants;
using Billing.Data;
using Microsoft.EntityFrameworkCore;

namespace Billing.Services.Billing;

/// <summary>
/// Deactivates organizations whose Plan grace period has ended.
/// Stripe reports the payment failure, while this local job applies the
/// product access consequence after the 14-day grace period.
/// </summary>
public sealed class PlanGracePeriodExpirationService
{
    private readonly BillingDbContext _context;
    private readonly ILogger<PlanGracePeriodExpirationService> _logger;

    public PlanGracePeriodExpirationService(
        BillingDbContext context,
        ILogger<PlanGracePeriodExpirationService> logger)
    {
        _context = context;
        _logger = logger;
    }

    public async Task DeactivateExpiredOrganizationsAsync(
        CancellationToken cancellationToken = default)
    {
        var now = DateTime.UtcNow;

        // Only Plan invoices trigger organization-wide deactivation. Add-on
        // grace-period expiry must disable that Add-on Feature, not the whole
        // tenant website.
        var organizationIds = await _context.Invoices
            .Where(invoice =>
                invoice.InvoiceStatus == InvoiceStatus.Overdue &&
                invoice.TotalAmount > 0 &&
                invoice.GracePeriodEndDate.HasValue &&
                invoice.GracePeriodEndDate <= now &&
                invoice.Organization.IsActive == true &&
                invoice.OrganizationSubscription != null &&
                invoice.OrganizationSubscription.Status == SubscriptionStatus.PastDue)
            .Select(invoice => invoice.OrganizationId)
            .Distinct()
            .ToListAsync(cancellationToken);

        if (organizationIds.Count == 0)
            return;

        var organizations = await _context.Organizations
            .Where(organization => organizationIds.Contains(organization.OrganizationId))
            .ToListAsync(cancellationToken);

        var tenants = await _context.Tenantregistries
            .Where(tenant => organizationIds.Contains(tenant.OrganizationId))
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

        _logger.LogWarning(
            "Deactivated {OrganizationCount} organizations after Plan grace periods expired.",
            organizations.Count);
    }
}
