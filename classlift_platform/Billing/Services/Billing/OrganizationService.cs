using Billing.Constants;
using Billing.Data;
using Billing.Interfaces;
using Billing.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Caching.Memory;
using Billing.Services.Integrations;

namespace Billing.Services.Billing;

public class OrganizationService
{
    private readonly BillingDbContext _context;
    private readonly IDatabaseProvisioner _databaseProvisioner;
    private readonly IMemoryCache _cache;
    private readonly StripeService _stripe;

    public OrganizationService(
        BillingDbContext context,
        IDatabaseProvisioner databaseProvisioner,
        IMemoryCache cache,
        StripeService stripe)
    {
        _context = context;
        _databaseProvisioner = databaseProvisioner;
        _cache = cache;
        _stripe = stripe;
    }

    /// <summary>
    /// Schedules cancellation at the end of the current Stripe billing period
    /// when an organization administrator voluntarily cancels.
    /// The local subscription remains usable until Stripe confirms cancellation.
    /// </summary>
    public async Task RequestOrganizationCancellationAsync(int organizationId, CancellationToken cancellationToken = default)
    {
        var organization = await _context.Organizations
            .Include(o => o.OrganizationSubscriptions)
            .SingleOrDefaultAsync(o => o.OrganizationId == organizationId, cancellationToken);
        if (organization == null) throw new InvalidOperationException("Organization not found.");

        foreach (var subscription in organization.OrganizationSubscriptions
                     .Where(s => s.Status is SubscriptionStatus.Active or SubscriptionStatus.Trial))
            await _stripe.CancelStripeSubscriptionAsync(subscription.StripeSubscriptionId!, false, cancellationToken);

        var addOnSubscriptions = await _context.OrganizationAddOnSubscriptions
            .Where(s => s.OrganizationId == organizationId)
            .ToListAsync(cancellationToken);
        foreach (var subscription in addOnSubscriptions
                     .Where(s => s.Status is AddOnStatus.Active or AddOnStatus.Trial))
            await _stripe.CancelStripeSubscriptionAsync(subscription.StripeSubscriptionId!, false, cancellationToken);
    }

    /// <summary>
    /// Completes an organization cancellation after Stripe sends
    /// customer.subscription.deleted. This delayed-cancellation path performs
    /// the same local cleanup as the immediate ClassLift-admin cancellation.
    /// </summary>
    public async Task FinalizeStripeOrganizationCancellationAsync(
        string stripeSubscriptionId,
        CancellationToken cancellationToken = default)
    {
        var planSubscription = await _context.OrganizationSubscriptions
            .SingleOrDefaultAsync(s => s.StripeSubscriptionId == stripeSubscriptionId, cancellationToken);
        if (planSubscription == null) return;

        var organization = await _context.Organizations
            .Include(o => o.Tenantregistries)
            .SingleOrDefaultAsync(o => o.OrganizationId == planSubscription.OrganizationId, cancellationToken);
        if (organization == null) return;

        var now = DateTime.UtcNow;
        organization.IsActive = false;
        organization.CurrentPlanId = null;
        organization.UpdatedAt = now;
        foreach (var tenant in organization.Tenantregistries)
        {
            tenant.IsActive = false;
            tenant.UpdatedAt = now;
        }

        var localSubscriptions = await _context.OrganizationSubscriptions
            .Where(s => s.OrganizationId == organization.OrganizationId && s.Status != SubscriptionStatus.Cancelled)
            .ToListAsync(cancellationToken);
        foreach (var subscription in localSubscriptions)
        {
            var oldStatus = subscription.Status;
            subscription.Status = SubscriptionStatus.Cancelled;
            subscription.EndDate ??= now;
            subscription.CancelledAt ??= now;
            subscription.AutoRenew = 0;
            subscription.CancelAtPeriodEnd = false;
            subscription.UpdatedAt = now;

            if (!await _context.SubscriptionEvents.AnyAsync(e =>
                    e.OrganizationSubscriptionId == subscription.OrganizationSubscriptionId &&
                    e.EventType == SubscriptionEventTypes.Cancelled &&
                    e.NewStatus == SubscriptionStatus.Cancelled,
                    cancellationToken))
            {
                _context.SubscriptionEvents.Add(new SubscriptionEvent
                {
                    OrganizationId = organization.OrganizationId,
                    OrganizationSubscriptionId = subscription.OrganizationSubscriptionId,
                    EventType = SubscriptionEventTypes.Cancelled,
                    OldPlanId = subscription.PlanId,
                    OldStatus = oldStatus,
                    NewStatus = SubscriptionStatus.Cancelled,
                    EffectiveAt = now,
                    CreatedAt = now,
                    CreatedBy = "Stripe",
                    Reason = "Stripe Subscription reached its cancellation date."
                });
            }
        }

        var addOnSubscriptions = await _context.OrganizationAddOnSubscriptions
            .Where(s => s.OrganizationId == organization.OrganizationId && s.Status != AddOnStatus.Cancelled)
            .ToListAsync(cancellationToken);
        foreach (var subscription in addOnSubscriptions)
        {
            subscription.Status = AddOnStatus.Cancelled;
            subscription.EndDate ??= now;
            subscription.CancelledAt ??= now;
            subscription.AutoRenew = false;
            subscription.CancelAtPeriodEnd = false;
            subscription.UpdatedAt = now;
        }

        await _context.SaveChangesAsync(cancellationToken);
        _cache.Remove($"feature-context-{organization.OrganizationId}");
    }

    public async Task<Organization> CancelOrganizationAsync(
        int organizationId,
        string cancelledBy = "admin",
        string? reason = null)
    {
        var organization = await _context.Organizations
            .Include(o => o.OrganizationSubscriptions)
            .Include(o => o.Tenantregistries)
            .FirstOrDefaultAsync(o => o.OrganizationId == organizationId);

        if (organization == null)
            throw new InvalidOperationException("Organization not found.");

        var now = DateTime.UtcNow;
        var cancellableSubscriptions = organization.OrganizationSubscriptions
            .Where(s => s.Status is SubscriptionStatus.Active
                or SubscriptionStatus.Trial
                or SubscriptionStatus.Suspended)
            .ToList();

        // ClassLift 管理员强制停用时立即取消 Stripe 上的 Plan 和 Add-on
        // subscriptions，避免本地已停用但 Stripe 仍继续扣款。
        foreach (var subscription in cancellableSubscriptions)
            await _stripe.CancelStripeSubscriptionAsync(subscription.StripeSubscriptionId!, true);

        var cancellableAddOnSubscriptions = await _context.OrganizationAddOnSubscriptions
            .Where(s => s.OrganizationId == organizationId &&
                        (s.Status == AddOnStatus.Active || s.Status == AddOnStatus.Trial))
            .ToListAsync();
        foreach (var subscription in cancellableAddOnSubscriptions)
            await _stripe.CancelStripeSubscriptionAsync(subscription.StripeSubscriptionId!, true);

        organization.IsActive = false;
        organization.CurrentPlanId = null;
        organization.UpdatedAt = now;

        foreach (var tenant in organization.Tenantregistries)
        {
            tenant.IsActive = false;
            tenant.UpdatedAt = now;
        }

        foreach (var subscription in cancellableSubscriptions)
        {
            var oldStatus = subscription.Status;
            subscription.Status = SubscriptionStatus.Cancelled;
            subscription.EndDate = now;
            subscription.CancelledAt = now;
            subscription.AutoRenew = 0;
            subscription.UpdatedAt = now;

            _context.SubscriptionEvents.Add(new SubscriptionEvent
            {
                OrganizationId = organizationId,
                OrganizationSubscriptionId = subscription.OrganizationSubscriptionId,
                EventType = SubscriptionEventTypes.Cancelled,
                OldPlanId = subscription.PlanId,
                NewPlanId = null,
                OldStatus = oldStatus,
                NewStatus = SubscriptionStatus.Cancelled,
                EffectiveAt = now,
                CreatedAt = now,
                CreatedBy = cancelledBy,
                Reason = reason ?? "Organization cancelled from admin portal"
            });
        }

        await _context.SaveChangesAsync();
        _cache.Remove($"feature-context-{organizationId}");

        return organization;
    }

    public async Task DeleteOrganizationAsync(int organizationId)
    {
        var organization = await _context.Organizations
            .Include(o => o.Tenantregistries)
            .FirstOrDefaultAsync(o => o.OrganizationId == organizationId);

        if (organization == null)
            throw new InvalidOperationException("Organization not found.");

        if (organization.IsActive != false)
            throw new InvalidOperationException(
                "Organization must be cancelled before it can be deleted.");

        var tenantDatabaseNames = organization.Tenantregistries
            .Select(t => t.DatabaseName)
            .Where(name => !string.IsNullOrWhiteSpace(name))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        IDbContextTransaction? transaction = null;
        if (_context.Database.IsRelational())
            transaction = await _context.Database.BeginTransactionAsync();

        try
        {
            var subscriptions = await _context.OrganizationSubscriptions
                .Where(s => s.OrganizationId == organizationId)
                .ToListAsync();
            var subscriptionIds = subscriptions
                .Select(s => s.OrganizationSubscriptionId)
                .ToList();
            var invoices = await _context.Invoices
                .Where(i => i.OrganizationId == organizationId)
                .ToListAsync();
            var invoiceIds = invoices.Select(i => i.InvoiceId).ToList();

            var payments = await _context.Payments
                .Where(p => invoiceIds.Contains(p.InvoiceId))
                .ToListAsync();
            var events = await _context.SubscriptionEvents
                .Where(e => e.OrganizationId == organizationId
                    || (e.OrganizationSubscriptionId != null
                        && subscriptionIds.Contains(e.OrganizationSubscriptionId.Value)))
                .ToListAsync();

            _context.Payments.RemoveRange(payments);
            _context.Invoices.RemoveRange(invoices);
            _context.SubscriptionEvents.RemoveRange(events);
            _context.OrganizationSubscriptions.RemoveRange(subscriptions);
            _context.Tenantregistries.RemoveRange(organization.Tenantregistries);
            _context.Organizations.Remove(organization);

            await _context.SaveChangesAsync();

            foreach (var databaseName in tenantDatabaseNames)
                await _databaseProvisioner.DeleteDatabaseAsync(databaseName);

            if (transaction != null)
                await transaction.CommitAsync();

            _cache.Remove($"feature-context-{organizationId}");
        }
        catch
        {
            if (transaction != null)
                await transaction.RollbackAsync();
            throw;
        }
        finally
        {
            if (transaction != null)
                await transaction.DisposeAsync();
        }
    }
}
