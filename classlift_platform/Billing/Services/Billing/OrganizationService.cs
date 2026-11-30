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
    /// 为机构管理员安排当前 Plan 在 Stripe 当前计费周期结束时取消。
    /// 这个入口只处理 Plan，不会取消任何 Add-on；Add-on 必须单独操作。
    /// 本地 Plan 在收到 Stripe 删除 Webhook 前仍然保持可用。
    /// </summary>
    public async Task RequestOrganizationCancellationAsync(int organizationId, CancellationToken cancellationToken = default)
    {
        var organization = await _context.Organizations
            .Include(o => o.OrganizationSubscriptions)
            .SingleOrDefaultAsync(o => o.OrganizationId == organizationId, cancellationToken);
        if (organization == null) throw new InvalidOperationException("Organization not found.");

        var subscription = organization.OrganizationSubscriptions
            .Where(s => s.Status is SubscriptionStatus.Active or SubscriptionStatus.Trial or SubscriptionStatus.PastDue)
            .OrderByDescending(s => s.CreatedAt)
            .FirstOrDefault();
        if (subscription == null)
            throw new InvalidOperationException("The organization does not have a cancellable Plan subscription.");

        if (string.IsNullOrWhiteSpace(subscription.StripeSubscriptionId))
            throw new InvalidOperationException("The Plan does not have a Stripe Subscription ID.");

        if (subscription.CancelAtPeriodEnd)
            throw new InvalidOperationException("The Plan is already scheduled for cancellation.");

        var hasActiveAddOns = await _context.OrganizationAddOnSubscriptions
            .AnyAsync(s => s.OrganizationId == organizationId &&
                           (s.Status == AddOnStatus.Active ||
                            s.Status == AddOnStatus.Trial ||
                            s.Status == AddOnStatus.Grace ||
                            s.Status == AddOnStatus.PastDue) &&
                           !s.CancelAtPeriodEnd, cancellationToken);
        if (hasActiveAddOns)
            throw new InvalidOperationException("Cancel all active add-ons at period end before cancelling the Plan.");

        var alreadyRequested = await _context.SubscriptionCancellationRequestItems
            .AnyAsync(i => i.Scope == "Plan" &&
                           i.OrganizationSubscriptionId == subscription.OrganizationSubscriptionId &&
                           (i.Status == "CancellationRequested" || i.Status == "Cancelled"),
                cancellationToken);
        if (alreadyRequested)
            throw new InvalidOperationException("Cancellation has already been requested for this Plan.");

        var request = new SubscriptionCancellationRequest
        {
            OrganizationId = organizationId,
            CancellationType = "OrganizationRequested",
            Status = "Pending",
            Reason = "Organization administrator requested Plan cancellation at period end.",
            CreatedAt = DateTime.UtcNow
        };
        var item = new SubscriptionCancellationRequestItem
        {
            Request = request,
            Scope = "Plan",
            OrganizationSubscriptionId = subscription.OrganizationSubscriptionId,
            StripeSubscriptionId = subscription.StripeSubscriptionId,
            Status = "Pending"
        };
        request.Items.Add(item);
        _context.SubscriptionCancellationRequests.Add(request);

        try
        {
            // 只设置 Stripe cancel_at_period_end=true，当前周期仍然可以使用 Plan。
            await _stripe.CancelStripeSubscriptionAsync(
                subscription.StripeSubscriptionId,
                immediately: false,
                cancellationToken);

            item.Status = "CancellationRequested";
            item.CancellationRequestedAt = DateTime.UtcNow;
            request.Status = "WaitingForPlanWebhook";
            request.PlanCancellationRequestedAt = DateTime.UtcNow;
            request.LastError = null;

            // 这些字段用于页面显示“已安排取消”，不是最终取消状态。
            subscription.CancelAtPeriodEnd = true;
            subscription.AutoRenew = 0;
            subscription.UpdatedAt = DateTime.UtcNow;
        }
        catch (Exception ex)
        {
            item.Status = "Failed";
            item.LastError = ex.Message;
            request.Status = "Failed";
            request.LastError = ex.Message;
            request.RetryCount++;
            await _context.SaveChangesAsync(cancellationToken);
            throw;
        }

        await _context.SaveChangesAsync(cancellationToken);
    }

    /// <summary>
    /// 为机构管理员单独安排一个 Add-on 在当前计费周期结束时取消。
    ///
    /// 该方法只设置 Stripe 的 cancel_at_period_end，不会立即停止 Add-on，
    /// 也不会影响 Plan 或机构的其他 Add-on。Stripe 到期后发送
    /// customer.subscription.deleted Webhook，系统才把本地状态改为 Cancelled。
    /// </summary>
    public async Task RequestOrganizationAddOnCancellationAsync(
        int organizationId,
        int organizationAddOnSubscriptionId,
        CancellationToken cancellationToken = default)
    {
        var subscription = await _context.OrganizationAddOnSubscriptions
            .SingleOrDefaultAsync(s =>
                s.OrganizationAddOnSubscriptionId == organizationAddOnSubscriptionId &&
                s.OrganizationId == organizationId,
                cancellationToken);

        if (subscription == null)
            throw new InvalidOperationException("Add-on subscription not found.");

        if (subscription.Status is AddOnStatus.Cancelled or AddOnStatus.Expired)
            throw new InvalidOperationException("This Add-on is already inactive.");

        if (string.IsNullOrWhiteSpace(subscription.StripeSubscriptionId))
            throw new InvalidOperationException("The Add-on does not have a Stripe Subscription ID.");

        if (subscription.CancelAtPeriodEnd)
            throw new InvalidOperationException("This Add-on is already scheduled for cancellation.");

        // 机构管理员的取消也必须持久化，因为 Stripe 到期后的删除确认是异步
        // Webhook。每次请求只对应当前这个 Add-on。
        var alreadyRequested = await _context.SubscriptionCancellationRequestItems
            .AnyAsync(i => i.Scope == "AddOn" &&
                           i.OrganizationAddOnSubscriptionId == organizationAddOnSubscriptionId &&
                           (i.Status == "CancellationRequested" || i.Status == "Cancelled"),
                cancellationToken);
        if (alreadyRequested)
            throw new InvalidOperationException("Cancellation has already been requested for this Add-on.");

        var request = new SubscriptionCancellationRequest
        {
            OrganizationId = organizationId,
            CancellationType = "OrganizationRequested",
            Status = "Pending",
            Reason = "Organization administrator requested cancellation at period end.",
            CreatedAt = DateTime.UtcNow
        };
        var item = new SubscriptionCancellationRequestItem
        {
            Request = request,
            Scope = "AddOn",
            OrganizationAddOnSubscriptionId = organizationAddOnSubscriptionId,
            StripeSubscriptionId = subscription.StripeSubscriptionId,
            Status = "Pending"
        };
        request.Items.Add(item);
        _context.SubscriptionCancellationRequests.Add(request);

        // immediately=false 表示只设置 Stripe cancel_at_period_end=true，
        // 保留当前计费周期的使用权；这不是立即取消。
        try
        {
            await _stripe.CancelStripeSubscriptionAsync(
                subscription.StripeSubscriptionId,
                immediately: false,
                cancellationToken);

            item.Status = "CancellationRequested";
            item.CancellationRequestedAt = DateTime.UtcNow;
            request.Status = "WaitingForAddOnWebhook";
            request.LastError = null;
        }
        catch (Exception ex)
        {
            // Stripe 请求失败时保存错误，避免管理员无法判断失败原因。
            item.Status = "Failed";
            item.LastError = ex.Message;
            request.Status = "Failed";
            request.LastError = ex.Message;
            request.RetryCount++;
            await _context.SaveChangesAsync(cancellationToken);
            throw;
        }

        // Stripe customer.subscription.updated Webhook 会同步正确的
        // CurrentPeriodEnd。这里仅保存“已安排周期末取消”的显示状态，
        // 绝不能提前把 Status 标记为 Cancelled。
        subscription.CancelAtPeriodEnd = true;
        subscription.AutoRenew = false;
        subscription.UpdatedAt = DateTime.UtcNow;
        await _context.SaveChangesAsync(cancellationToken);
    }

    /// <summary>
    /// Completes the local organization cleanup after Stripe confirms that the
    /// Plan subscription was deleted. Add-ons are intentionally not touched here;
    /// Add-on cancellation is an independent manual operation in phase one.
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

        // Stripe 已经确认 Plan 取消后，Organization 才可以失去当前 Plan，
        // 并停止使用需要付费订阅的功能。
        organization.IsActive = false;
        organization.CurrentPlanId = null;
        organization.UpdatedAt = now;

        // Organization 可能对应多个 Tenant Registry；所有 Tenant 都要与
        // Organization 的最终状态保持一致。
        foreach (var tenant in organization.Tenantregistries)
        {
            tenant.IsActive = false;
            tenant.UpdatedAt = now;
        }

        // 同一机构可能存在历史 Plan 记录；这里只收尾尚未取消的本地 Plan。
        var localSubscriptions = await _context.OrganizationSubscriptions
            .Where(s => s.OrganizationId == organization.OrganizationId && s.Status != SubscriptionStatus.Cancelled)
            .ToListAsync(cancellationToken);
        foreach (var subscription in localSubscriptions)
        {
            // 这里处理的是 Stripe 已确认删除后的本地同步，不是再次调用 Stripe。
            subscription.Status = SubscriptionStatus.Cancelled;
            subscription.EndDate ??= now;
            subscription.CancelledAt ??= now;
            subscription.AutoRenew = 0;
            subscription.CancelAtPeriodEnd = false;
            subscription.UpdatedAt = now;

        }

        // Add-on 故意不在这里处理。第一阶段要求 Add-on 由管理员逐个取消，
        // 并由各自的 Add-on Webhook 独立更新本地状态。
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

        var cancellableSubscriptions = organization.OrganizationSubscriptions
            .Where(s => s.Status is SubscriptionStatus.Active
                or SubscriptionStatus.Trial
                or SubscriptionStatus.Suspended)
            .ToList();

        // ClassLift 管理员强制停用也必须遵循 Stripe 唯一来源原则：这里只发起
        // Stripe 立即取消请求，不修改本地 Organization、tenant 或 subscription。
        // Plan 的 customer.subscription.deleted Webhook 会统一完成本地停用，
        // 然后再发起 Add-on 的 Stripe 取消请求。
        foreach (var subscription in cancellableSubscriptions)
        {
            if (string.IsNullOrWhiteSpace(subscription.StripeSubscriptionId))
                throw new InvalidOperationException("The active Plan does not have a Stripe Subscription ID.");

            await _stripe.CancelStripeSubscriptionAsync(
                subscription.StripeSubscriptionId,
                immediately: true);
        }

        return organization;
    }

    /// <summary>
    /// 启动 Add-on 的立即取消流程。
    ///
    /// 这里只调用 Stripe 的取消 API，并将请求状态保存到本地持久化表；
    /// 不能在这里直接把本地 Add-on 改成 Cancelled，因为 Stripe 可能调用失败，
    /// 而且真正的取消结果必须以 customer.subscription.deleted Webhook 为准。
    /// 收到 Webhook 后，再由 Webhook 处理逻辑更新本地 Add-on 状态。
    /// </summary>
    public async Task RequestImmediateAddOnCancellationAsync(
        int organizationId,
        int organizationAddOnSubscriptionId,
        string? requestedByUserId = null,
        string? reason = null,
        CancellationToken cancellationToken = default)
    {
        var addOnSubscription = await _context.OrganizationAddOnSubscriptions
            .SingleOrDefaultAsync(s =>
                s.OrganizationAddOnSubscriptionId == organizationAddOnSubscriptionId &&
                s.OrganizationId == organizationId,
                cancellationToken);

        if (addOnSubscription == null)
            throw new InvalidOperationException("Add-on subscription not found.");

        if (addOnSubscription.Status == AddOnStatus.Cancelled)
            throw new InvalidOperationException("This Add-on is already cancelled.");

        if (string.IsNullOrWhiteSpace(addOnSubscription.StripeSubscriptionId))
            throw new InvalidOperationException("The Add-on does not have a Stripe Subscription ID.");

        // 每次人工操作只针对当前点击的一个 Add-on，因此每个 Add-on
        // 都建立独立的取消请求，不判断机构其他 Add-on 的状态。
        var existingRequest = await _context.SubscriptionCancellationRequestItems
            .AnyAsync(i => i.Scope == "AddOn" &&
                           i.OrganizationAddOnSubscriptionId == organizationAddOnSubscriptionId &&
                           (i.Status == "CancellationRequested" || i.Status == "Cancelled"),
                cancellationToken);
        if (existingRequest)
            throw new InvalidOperationException("Cancellation has already been requested for this Add-on.");

        var request = new SubscriptionCancellationRequest
        {
            OrganizationId = organizationId,
            CancellationType = "ClassLiftForced",
            Status = "CancellingAddOns",
            RequestedByUserId = requestedByUserId,
            Reason = reason,
            CreatedAt = DateTime.UtcNow
        };
        var item = new SubscriptionCancellationRequestItem
        {
            Request = request,
            Scope = "AddOn",
            OrganizationAddOnSubscriptionId = organizationAddOnSubscriptionId,
            StripeSubscriptionId = addOnSubscription.StripeSubscriptionId,
            Status = "Pending"
        };
        request.Items.Add(item);
        _context.SubscriptionCancellationRequests.Add(request);

        try
        {
            // Stripe 取消成功只代表 Stripe 接受了请求，不代表 Webhook 已经到达；
            // 因此先保存 CancellationRequested，等待异步 Webhook 完成最终状态更新。
            await _stripe.CancelStripeSubscriptionAsync(
                addOnSubscription.StripeSubscriptionId,
                immediately: true,
                cancellationToken);

            item.Status = "CancellationRequested";
            item.CancellationRequestedAt = DateTime.UtcNow;
            item.LastError = null;
            request.Status = "WaitingForAddOnWebhook";
            request.LastError = null;
        }
        catch (Exception ex)
        {
            // 保留错误和重试次数，方便管理员后续重新发起取消。
            item.Status = "Failed";
            item.LastError = ex.Message;
            request.Status = "Failed";
            request.LastError = ex.Message;
            request.RetryCount++;
            await _context.SaveChangesAsync(cancellationToken);
            throw;
        }

        await _context.SaveChangesAsync(cancellationToken);
    }

    /// <summary>
    /// 启动当前机构 Plan 的人工取消流程。
    /// 这里只向 Stripe 发起立即取消请求，不直接修改本地 Plan、Organization
    /// 或 Tenant；本地最终状态必须等待 customer.subscription.deleted Webhook。
    /// 当前实现只记录并处理这个 Plan，不检查其他 Add-on 的状态。
    /// </summary>
    public async Task RequestManualPlanCancellationAsync(
        int organizationId,
        string? requestedByUserId = null,
        string? reason = null,
        CancellationToken cancellationToken = default)
    {
        var subscription = await _context.OrganizationSubscriptions
            .Where(s => s.OrganizationId == organizationId &&
                        (s.Status == SubscriptionStatus.Active ||
                         s.Status == SubscriptionStatus.Trial ||
                         s.Status == SubscriptionStatus.PastDue ||
                         s.Status == SubscriptionStatus.Suspended))
            .OrderByDescending(s => s.CreatedAt)
            .FirstOrDefaultAsync(cancellationToken);

        if (subscription == null)
            throw new InvalidOperationException("The organization does not have a cancellable Plan subscription.");

        if (string.IsNullOrWhiteSpace(subscription.StripeSubscriptionId))
            throw new InvalidOperationException("The Plan does not have a Stripe Subscription ID.");

        var alreadyRequested = await _context.SubscriptionCancellationRequestItems
            .AnyAsync(i => i.Scope == "Plan" &&
                           i.OrganizationSubscriptionId == subscription.OrganizationSubscriptionId &&
                           (i.Status == "CancellationRequested" || i.Status == "Cancelled"),
                cancellationToken);
        if (alreadyRequested)
            throw new InvalidOperationException("Cancellation has already been requested for this Plan.");

        var request = new SubscriptionCancellationRequest
        {
            OrganizationId = organizationId,
            CancellationType = "ClassLiftForced",
            Status = "WaitingForPlanWebhook",
            RequestedByUserId = requestedByUserId,
            Reason = reason,
            CreatedAt = DateTime.UtcNow
        };
        request.Items.Add(new SubscriptionCancellationRequestItem
        {
            Request = request,
            Scope = "Plan",
            OrganizationSubscriptionId = subscription.OrganizationSubscriptionId,
            StripeSubscriptionId = subscription.StripeSubscriptionId,
            Status = "Pending"
        });
        _context.SubscriptionCancellationRequests.Add(request);

        try
        {
            // Stripe API 接受请求不等于订阅已经取消，最终结果必须由 Webhook 确认。
            await _stripe.CancelStripeSubscriptionAsync(
                subscription.StripeSubscriptionId,
                immediately: true,
                cancellationToken);

            request.Items.Single().Status = "CancellationRequested";
            request.Items.Single().CancellationRequestedAt = DateTime.UtcNow;
            request.PlanCancellationRequestedAt = DateTime.UtcNow;
            request.LastError = null;
        }
        catch (Exception ex)
        {
            request.Status = "Failed";
            request.LastError = ex.Message;
            request.RetryCount++;
            request.Items.Single().Status = "Failed";
            request.Items.Single().LastError = ex.Message;
            await _context.SaveChangesAsync(cancellationToken);
            throw;
        }

        await _context.SaveChangesAsync(cancellationToken);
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
