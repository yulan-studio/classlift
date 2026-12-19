using Billing.Configuration;
using Billing.Constants;
using Billing.Data;
using Billing.Models;
using Billing.Services.Billing;
using Microsoft.AspNetCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Stripe;
using Stripe.Checkout;
using PlatformInvoice = Billing.Models.Invoice;
using PlatformInvoiceService = Billing.Services.Billing.InvoiceService;

namespace Billing.Services.Integrations;

public sealed class StripeService
{
    // Stripe 是付款和订阅状态的最终来源；本地数据库只保存同步后的业务状态。
    // 初始购买和 Add-on 购买都先经过 Checkout，不能在创建 Checkout 时提前把
    // Organization、Subscription 或 Invoice 标记为已付款。
    //
    // 主要 Webhook 分工：
    // - checkout.session.completed：建立本地 Subscription，并激活 Plan/Add-on。
    // - invoice.paid：建立或更新本地 Invoice/Payment，并恢复 PastDue 状态。
    // - invoice.payment_failed：建立或更新 Overdue Invoice，并开始 Grace Period。
    // - customer.subscription.updated/deleted：同步取消和周期信息。
    private readonly BillingDbContext _db;
    private readonly StripeSettings _settings;
    private readonly PaymentService _payments;
    private readonly PlatformInvoiceService _invoices;

    public StripeService(BillingDbContext db, IOptions<StripeSettings> settings, PaymentService payments, PlatformInvoiceService invoices)
    { _db = db; _settings = settings.Value; _payments = payments; _invoices = invoices; }

    /// <summary>
    /// Change Plan for an organization that already has a Stripe subscription.
    ///
    /// Important behavior:
    /// - Do not create a second Stripe subscription.
    /// - Update the existing recurring price in place.
    /// - Keep the existing billing cycle anchor, so the period start/end dates
    ///   remain aligned with the original subscription.
    /// - always_invoice asks Stripe to create and attempt the proration invoice
    ///   immediately. Stripe calculates the remaining-period charge or credit.
    /// - Synchronize the local Plan after Stripe accepts the update.
    ///
    /// First-time purchases, and legacy records without StripeSubscriptionId,
    /// intentionally continue through CreatePlanCheckoutSessionAsync instead.
    /// </summary>
    public async Task ChangePlanSubscriptionAsync(
        OrganizationSubscription subscription,
        int planId,
        int coachCount,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(subscription.StripeSubscriptionId))
            throw new InvalidOperationException("The Plan does not have a Stripe Subscription ID.");

        var plan = await _db.Subscriptionplans
            .SingleOrDefaultAsync(p => p.PlanId == planId && p.IsActive, cancellationToken);
        if (plan == null) throw new InvalidOperationException("The selected plan is not available.");

        StripeConfiguration.ApiKey = _settings.SecretKey;
        var stripeSubscriptions = new SubscriptionService();
        var stripeSubscription = await stripeSubscriptions.GetAsync(
            subscription.StripeSubscriptionId,
            cancellationToken: cancellationToken);
        var item = stripeSubscription.Items?.Data?.FirstOrDefault();
        if (item == null) throw new InvalidOperationException("The Stripe Plan subscription has no line item.");

        var price = await new PriceService().CreateAsync(new PriceCreateOptions
        {
            Currency = "cad",
            UnitAmount = checked((long)Math.Round(plan.PricePerCoach * coachCount * 100m, 0)),
            ProductData = new PriceProductDataOptions { Name = plan.PlanName },
            Recurring = new PriceRecurringOptions { Interval = "month" }
        }, cancellationToken: cancellationToken);

        var updated = await stripeSubscriptions.UpdateAsync(
            subscription.StripeSubscriptionId,
            new SubscriptionUpdateOptions
            {
                Items = new List<SubscriptionItemOptions>
                {
                    new() { Id = item.Id, Price = price.Id, Quantity = 1 }
                },
                ProrationBehavior = "always_invoice",
                BillingCycleAnchor = SubscriptionBillingCycleAnchor.Unchanged
            },
            cancellationToken: cancellationToken);

        subscription.PlanId = planId;
        subscription.MonthlyPricePerCoach = plan.PricePerCoach;
        // The billing cycle anchor is unchanged during a plan change. Do not
        // replace the stored period end with the proration line item's end,
        // which can be the plan-change date.
        subscription.UpdatedAt = DateTime.UtcNow;
        var organization = await _db.Organizations
            .SingleAsync(o => o.OrganizationId == subscription.OrganizationId, cancellationToken);
        organization.CurrentPlanId = planId;
        organization.UpdatedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync(cancellationToken);
    }

    /// <summary>
    /// 创建 Plan 的 Stripe Subscription Checkout Session。
    ///
    /// 用途：机构第一次购买 Plan，或更换到新的 Plan 时使用。
    /// 付款模式：Stripe subscription（订阅模式），不是一次性付款。
    /// 计费方式：根据机构 tenant 数据库中实际的 Coach 数量计算，
    /// 月费等于 Plan.PricePerCoach 乘以 Coach 数量。
    ///
    /// 付款成功后，后续的每个计费周期由 Stripe 自动扣款。
    /// 该方法会在 Checkout Session 和 Stripe Subscription metadata 中写入
    /// billing_scope=plan，供 Webhook 区分 Plan 订阅事件和 Add-on 订阅事件。
    ///
    /// 注意：这个方法只负责创建 Stripe Checkout 页面，不直接把本地 Plan
    /// 标记为已付款或正式激活；本地状态应由 checkout.session.completed
    /// Webhook 在确认付款成功后更新。
    /// </summary>
    public async Task<string> CreatePlanCheckoutSessionAsync(
        int organizationId,
        int planId,
        string? createdByUserId = null,
        CancellationToken cancellationToken = default)
    {
        // 此方法同时服务于机构管理员自助购买和 ClassLift 管理员协助购买。
        // 两种场景都只创建 Stripe Checkout，不直接把本地 Plan 标记为 Active。
        // 付款完成后必须由 checkout.session.completed / invoice.paid Webhook 同步本地状态。
        if (string.IsNullOrWhiteSpace(_settings.SecretKey))
            throw new InvalidOperationException("Stripe payments are not configured. Please contact support.");
        if (!Uri.TryCreate(_settings.PublicBaseUrl, UriKind.Absolute, out var baseUri) ||
            (baseUri.Scheme != Uri.UriSchemeHttp && baseUri.Scheme != Uri.UriSchemeHttps))
            throw new InvalidOperationException("Stripe payment URL is not configured correctly. Please contact support.");

        var plan = await _db.Subscriptionplans.SingleOrDefaultAsync(p => p.PlanId == planId && p.IsActive, cancellationToken);
        if (plan == null) throw new InvalidOperationException("The selected plan is not available.");

        var organization = await _db.Organizations.SingleOrDefaultAsync(o => o.OrganizationId == organizationId, cancellationToken);
        if (organization == null) throw new InvalidOperationException("Organization not found.");

        var existing = await _db.OrganizationSubscriptions
            .Where(s => s.OrganizationId == organizationId &&
                        (s.Status == SubscriptionStatus.Active || s.Status == SubscriptionStatus.Trial))
            .OrderByDescending(s => s.CreatedAt)
            .FirstOrDefaultAsync(cancellationToken);
        if (existing?.PlanId == planId && !string.IsNullOrWhiteSpace(existing.StripeSubscriptionId))
            throw new InvalidOperationException("Organization is already subscribed to this plan.");

        var coachCount = Math.Max(1, await _invoices.GetCoachCountAsync(organizationId));
        // 只有机构第一次购买 Plan 才享有 Stripe Trial。
        // 已有 Active/Trial subscription 的机构执行 Change Plan 时不重新开始 Trial。
        var isInitialSubscription = existing == null;
        var trialPeriodDays = isInitialSubscription ? 30 : 0;

        // 创建机构时产生的 PlanSelected 记录表示“管理员选了初始 Plan”，
        // 还不是付款记录。这里把它转成 PendingPayment，并绑定新的 Checkout
        // Session；付款成功前仍然不设置 Organization.CurrentPlanId。
        var pendingChange = await _db.PendingPlanChanges
            .Where(p => p.OrganizationId == organizationId &&
                        p.RequestedPlanId == planId &&
                        p.Status == "PlanSelected")
            .OrderByDescending(p => p.CreatedAt)
            .FirstOrDefaultAsync(cancellationToken);

        if (pendingChange == null)
        {
            pendingChange = new PendingPlanChange
            {
                OrganizationId = organizationId,
                CurrentPlanId = existing?.PlanId,
                RequestedPlanId = planId,
                CreatedAt = DateTime.UtcNow
            };
            _db.PendingPlanChanges.Add(pendingChange);
        }

        pendingChange.CurrentPlanId = existing?.PlanId;
        pendingChange.CoachCount = coachCount;
        pendingChange.MonthlyAmount = plan.PricePerCoach * coachCount;
        pendingChange.Status = "PendingPayment";
        // 记录是哪位 ClassLift 管理员发起了后台协助付款；机构管理员自助购买时为空。
        pendingChange.CreatedByUserId = createdByUserId;
        pendingChange.CreatedAt = DateTime.UtcNow;
        pendingChange.ExpiresAt = DateTime.UtcNow.AddDays(1);
        await _db.SaveChangesAsync(cancellationToken);

        StripeConfiguration.ApiKey = _settings.SecretKey;
        var baseUrl = baseUri.ToString().TrimEnd('/');
        var metadata = new Dictionary<string, string>
        {
            ["billing_scope"] = BillingScope.Plan,
            ["organization_id"] = organizationId.ToString(),
            ["plan_id"] = planId.ToString(),
            ["coach_count"] = coachCount.ToString(),
            ["pending_plan_change_id"] = pendingChange.PendingPlanChangeId.ToString(),
            ["is_initial_subscription"] = isInitialSubscription.ToString().ToLowerInvariant()
        };
        var subscriptionData = new SessionSubscriptionDataOptions
        {
            Metadata = metadata
        };
        if (trialPeriodDays > 0)
            subscriptionData.TrialPeriodDays = trialPeriodDays;
        var session = await new SessionService().CreateAsync(new SessionCreateOptions
        {
            Mode = "subscription",
            SuccessUrl = $"{baseUrl}/organization/payment?payment=success",
            CancelUrl = $"{baseUrl}/organization/payment?payment=cancelled",
            ClientReferenceId = $"organization:{organizationId}:plan:{planId}",
            Metadata = metadata,
            // 首次购买时 Stripe 管理 30 天 Trial；Change Plan 时不设置 Trial。
            SubscriptionData = subscriptionData,
            LineItems = new List<SessionLineItemOptions>
            {
                new()
                {
                    // Create one recurring line item for the calculated monthly total.
                    // This avoids relying on Stripe's quantity multiplication for
                    // inline PriceData while preserving the coach count locally.
                    Quantity = 1,
                    PriceData = new SessionLineItemPriceDataOptions
                    {
                        Currency = "cad",
                        UnitAmount = checked((long)Math.Round(plan.PricePerCoach * coachCount * 100m, 0)),
                        ProductData = new SessionLineItemPriceDataProductDataOptions { Name = plan.PlanName },
                        Recurring = new SessionLineItemPriceDataRecurringOptions { Interval = "month" }
                    }
                }
            }
        }, cancellationToken: cancellationToken);

        pendingChange.StripeCheckoutSessionId = session.Id;
        await _db.SaveChangesAsync(cancellationToken);

        return session.Url;
    }

    /// <summary>
    /// 为一张已经存在的 Plan Invoice 创建 Stripe 一次性付款 Checkout Session。
    ///
    /// 这个方法不是用来创建 Plan Subscription 的；它不会建立订阅，也不会开启
    /// Stripe 自动续费。Plan Subscription 应使用 CreatePlanCheckoutSessionAsync。
    ///
    /// 保留这个方法主要有两个用途：
    /// 1. 自动扣款失败后，为客户提供人工补缴入口；
    /// 2. 为系统过去生成但尚未支付的历史 Invoice 提供支付入口。
    ///
    /// 付款成功后，checkout.session.completed webhook 会通过 invoice_id 找到本地
    /// Invoice，创建 Payment 记录，并把 Invoice 状态更新为 Paid。
    /// 这是一笔一次性 Invoice 付款，不会改变 Plan Subscription 的订阅周期。
    /// </summary>
    public async Task<string> CreatePlanInvoiceCheckoutSessionAsync(PlatformInvoice invoice, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(_settings.SecretKey))
            throw new InvalidOperationException("Stripe payments are not configured. Please contact support.");
        if (!Uri.TryCreate(_settings.PublicBaseUrl, UriKind.Absolute, out var baseUri) ||
            (baseUri.Scheme != Uri.UriSchemeHttp && baseUri.Scheme != Uri.UriSchemeHttps))
            throw new InvalidOperationException("Stripe payment URL is not configured correctly. Please contact support.");
        if (invoice.InvoiceStatus is "Paid" or "Cancelled") throw new InvalidOperationException("This invoice cannot be paid.");
        StripeConfiguration.ApiKey = _settings.SecretKey;
        var baseUrl = baseUri.ToString().TrimEnd('/');
        var session = await new SessionService().CreateAsync(new SessionCreateOptions
        {
            Mode = "payment",
            SuccessUrl = $"{baseUrl}/organization/invoice/{invoice.InvoiceId}?payment=success",
            CancelUrl = $"{baseUrl}/organization/invoice/{invoice.InvoiceId}?payment=cancelled",
            ClientReferenceId = invoice.InvoiceId.ToString(),
            Metadata = new Dictionary<string, string>
            {
                ["billing_scope"] = BillingScope.Plan,
                ["invoice_id"] = invoice.InvoiceId.ToString()
            },
            LineItems = new List<SessionLineItemOptions> { new()
            {
                Quantity = 1,
                PriceData = new SessionLineItemPriceDataOptions
                {
                    Currency = "cad",
                    UnitAmount = checked((long)Math.Round(invoice.TotalAmount * 100m, 0)),
                    ProductData = new SessionLineItemPriceDataProductDataOptions { Name = $"ClassLift invoice #{invoice.InvoiceId}" }
                }
            }}
        }, cancellationToken: cancellationToken);
        return session.Url;
    }

	/// <summary>
	/// 创建通用 Add-on 的 Stripe Subscription Checkout Session。
	/// 具体购买哪一个 Add-on 由 addOnKey 决定；价格、币种和 Plan eligibility
	/// 均从数据库中的 Add-on 定义读取。此方法只创建 Stripe Checkout，
	/// 不直接授予任何具体功能权限。
	/// </summary>
	public async Task<string> CreateAddOnCheckoutSessionAsync(
        int organizationId,
        string addOnKey,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(_settings.SecretKey))
            throw new InvalidOperationException("Stripe payments are not configured. Please contact support.");
        if (!Uri.TryCreate(_settings.PublicBaseUrl, UriKind.Absolute, out var baseUri) ||
            (baseUri.Scheme != Uri.UriSchemeHttp && baseUri.Scheme != Uri.UriSchemeHttps))
            throw new InvalidOperationException("Stripe payment URL is not configured correctly. Please contact support.");

        var addOn = await _db.AddOns
            .Include(a => a.PlanEligibilities)
            .SingleOrDefaultAsync(a =>
                a.AddOnKey == addOnKey && a.IsActive,
                cancellationToken);
        if (addOn == null)
            throw new InvalidOperationException($"The requested add-on '{addOnKey}' is not available.");

        var planSubscription = await _db.OrganizationSubscriptions
            .Where(s => s.OrganizationId == organizationId &&
                        (s.Status == SubscriptionStatus.Active || s.Status == SubscriptionStatus.Trial))
            .OrderByDescending(s => s.CreatedAt)
            .FirstOrDefaultAsync(cancellationToken);
        if (planSubscription == null || !addOn.PlanEligibilities.Any(e =>
                e.PlanId == planSubscription.PlanId && e.IsEligible))
            throw new InvalidOperationException($"The current plan is not eligible for the '{addOn.Name}' add-on.");

        var alreadySubscribed = await _db.OrganizationAddOnSubscriptions.AnyAsync(s =>
            s.OrganizationId == organizationId &&
            s.AddOnId == addOn.AddOnId &&
            (s.Status == AddOnStatus.Active || s.Status == AddOnStatus.Trial),
            cancellationToken);
        if (alreadySubscribed)
            throw new InvalidOperationException($"The '{addOn.Name}' add-on is already active for this organization.");

        // Trial eligibility is independent for each add-on. Historical records
        // count even when the previous subscription was cancelled or expired;
        // only the first subscription for this organization/add-on gets a trial.
        var hasPurchasedThisAddOn = await _db.OrganizationAddOnSubscriptions.AnyAsync(s =>
            s.OrganizationId == organizationId &&
            s.AddOnId == addOn.AddOnId,
            cancellationToken);
        var isInitialAddOnSubscription = !hasPurchasedThisAddOn;

        StripeConfiguration.ApiKey = _settings.SecretKey;
        var baseUrl = baseUri.ToString().TrimEnd('/');
        // Add-on key 是数据库中的稳定标识（activity_management），而页面路由使用
        // URL-friendly 的短横线格式（activity-management）。Checkout 返回地址必须
        // 使用页面路由，否则付款成功后会出现 404。
        var addOnPageSlug = addOn.AddOnKey == FeatureKeys.ActivityManagement
            ? "activity-management"
            : Uri.EscapeDataString(addOn.AddOnKey);
        var metadata = new Dictionary<string, string>
        {
            ["billing_scope"] = BillingScope.AddOn,
            ["organization_id"] = organizationId.ToString(),
            ["addon_key"] = addOn.AddOnKey,
            ["is_initial_addon_subscription"] = isInitialAddOnSubscription.ToString().ToLowerInvariant()
        };
        var subscriptionData = new SessionSubscriptionDataOptions
        {
            Metadata = new Dictionary<string, string>(metadata)
        };
        if (isInitialAddOnSubscription)
            subscriptionData.TrialPeriodDays = 30;

        var session = await new SessionService().CreateAsync(new SessionCreateOptions
        {
            Mode = "subscription",
            SuccessUrl = $"{baseUrl}/organization/addons/{addOnPageSlug}?payment=success",
            CancelUrl = $"{baseUrl}/organization/addons/{addOnPageSlug}?payment=cancelled",
            ClientReferenceId = $"organization:{organizationId}:addon:{addOn.AddOnKey}",
            Metadata = metadata,
            SubscriptionData = subscriptionData,
            LineItems = new List<SessionLineItemOptions>
            {
                new()
                {
                    Quantity = 1,
                    PriceData = new SessionLineItemPriceDataOptions
                    {
                        Currency = addOn.Currency.ToLowerInvariant(),
                        UnitAmount = checked((long)Math.Round(addOn.MonthlyPrice * 100m, 0)),
                        ProductData = new SessionLineItemPriceDataProductDataOptions
                        {
                            Name = addOn.Name
                        },
                        Recurring = new SessionLineItemPriceDataRecurringOptions { Interval = "month" }
                    }
                }
            }
        }, cancellationToken: cancellationToken);

        return session.Url;
    }

    public async Task ProcessPlanInvoiceCheckoutCompletedAsync(Session session, CancellationToken cancellationToken = default)
    {
        // 这是给“已有本地 Invoice 的一次性付款”使用的兼容入口。
        // 初始 Plan subscription 不走这里；初始 subscription 的本地 Invoice
        // 由下面的 invoice.paid webhook 处理。
        var rawId = session.Metadata.TryGetValue("invoice_id", out var metadataId) ? metadataId : session.ClientReferenceId;
        if (!int.TryParse(rawId, out var invoiceId)) throw new InvalidOperationException("Stripe session is missing invoice metadata.");
        var invoice = await _db.Invoices.Include(i => i.Payments).SingleOrDefaultAsync(i => i.InvoiceId == invoiceId, cancellationToken);
        if (invoice == null) throw new InvalidOperationException("Invoice not found.");
        if (session.PaymentStatus != "paid" || invoice.InvoiceStatus == "Paid") return;
        await _payments.RecordPaymentAsync(invoice.InvoiceId, "Stripe", session.PaymentIntentId ?? session.Id, invoice.TotalAmount, "CAD", $"Stripe Checkout session {session.Id}", cancellationToken: cancellationToken);
    }

    /// <summary>
    /// 处理 Stripe 的 checkout.session.completed webhook event。
    ///
    /// 这个 event 表示用户完成了 Stripe Checkout。此方法负责在本地创建或激活
    /// Plan subscription、更新机构当前 Plan，并完成 PendingPlanChange。
    /// 它主要处理首次购买或更换 Plan，不负责创建本地 Invoice/Payment 记录。
    /// 本地 Invoice/Payment 由 invoice.paid event 处理。
    /// </summary>
    public async Task ProcessPlanCheckoutCompletedAsync(Session session, CancellationToken cancellationToken = default)
    {
        // 事件顺序 A：checkout.session.completed 先到。
        // 本方法负责首次建立 Plan subscription、更新 Organization.CurrentPlanId，
        // 并把 PendingPlanChange 标记为 Paid。之后 invoice.paid 到达时，
        // 会通过 StripeSubscriptionId 找到这条记录，因此不会再次创建 subscription。
        if (!session.Metadata.TryGetValue("organization_id", out var rawOrganizationId) ||
            !int.TryParse(rawOrganizationId, out var organizationId) ||
            !session.Metadata.TryGetValue("plan_id", out var rawPlanId) ||
            !int.TryParse(rawPlanId, out var planId) ||
            string.IsNullOrWhiteSpace(session.SubscriptionId))
            throw new InvalidOperationException("Stripe plan session is missing subscription metadata.");

        if (session.PaymentStatus != "paid" && session.Status != "complete") return;

        var plan = await _db.Subscriptionplans.SingleOrDefaultAsync(p => p.PlanId == planId && p.IsActive, cancellationToken);
        if (plan == null) throw new InvalidOperationException("Stripe plan does not exist.");

        var existingByStripeId = await _db.OrganizationSubscriptions
            .SingleOrDefaultAsync(s => s.StripeSubscriptionId == session.SubscriptionId, cancellationToken);
        if (existingByStripeId != null) return;

        var pendingChange = await _db.PendingPlanChanges.SingleOrDefaultAsync(p =>
            p.StripeCheckoutSessionId == session.Id && p.Status == "PendingPayment", cancellationToken);
        if (pendingChange == null)
            throw new InvalidOperationException("Pending Plan change was not found for the Stripe Checkout session.");

        var now = DateTime.UtcNow;
        var stripeCurrentPeriodEnd = await GetStripeCurrentPeriodEndAsync(
            session.SubscriptionId,
            cancellationToken);
        var isInitialSubscription = session.Metadata.TryGetValue("is_initial_subscription", out var initialValue) &&
                                     bool.TryParse(initialValue, out var initial) && initial;
        var trialEnd = now.AddDays(30);
        var current = await _db.OrganizationSubscriptions
            .Where(s => s.OrganizationId == organizationId &&
                        (s.Status == SubscriptionStatus.Active || s.Status == SubscriptionStatus.Trial))
            .OrderByDescending(s => s.CreatedAt)
            .FirstOrDefaultAsync(cancellationToken);
        if (current != null)
        {
            current.Status = SubscriptionStatus.Cancelled;
            current.EndDate = now;
            current.AutoRenew = 0;
            current.UpdatedAt = now;
        }

        var subscription = new OrganizationSubscription
        {
            OrganizationId = organizationId,
            PlanId = planId,
            StartDate = now,
            Status = isInitialSubscription ? SubscriptionStatus.Trial : SubscriptionStatus.Active,
            IsTrial = isInitialSubscription ? (sbyte)1 : (sbyte)0,
            TrialStartDate = isInitialSubscription ? now : null,
            TrialEndDate = isInitialSubscription ? trialEnd : null,
            ActivatedAt = isInitialSubscription ? null : now,
            AutoRenew = 1,
            CurrentPeriodEnd = stripeCurrentPeriodEnd ?? now.AddMonths(1),
            MonthlyPricePerCoach = plan.PricePerCoach,
            StripeSubscriptionId = session.SubscriptionId,
            CancelAtPeriodEnd = false,
            CreatedAt = now
        };
        _db.OrganizationSubscriptions.Add(subscription);
        var organization = await _db.Organizations.SingleAsync(o => o.OrganizationId == organizationId, cancellationToken);
        organization.CurrentPlanId = planId;
        organization.UpdatedAt = now;
        pendingChange.Status = "Paid";
        pendingChange.StripeSubscriptionId = session.SubscriptionId;
        pendingChange.CompletedAt = now;
        await _db.SaveChangesAsync(cancellationToken);
        AddPlanSubscriptionEvent(
            organizationId,
            subscription.OrganizationSubscriptionId,
            isInitialSubscription ? SubscriptionEventTypes.TrialStarted : SubscriptionEventTypes.Created,
            null,
            subscription.Status,
            planId,
            "Created from Stripe checkout.");
        await _db.SaveChangesAsync(cancellationToken);
    }

    /// <summary>
    /// 处理 Stripe 的 invoice.paid webhook event。
    ///
    /// 这个 event 表示 Stripe 的 Invoice 已经成功付款。此方法负责将 Plan
    /// subscription 保持为 Active，并创建或更新本地 Plan Invoice 和 Payment。
    /// 它既可能处理首次订阅产生的第一张 Invoice，也可能处理之后每月自动续费的 Invoice。
    /// 它与 checkout.session.completed 是不同的 webhook event，不能相互替代。
    /// </summary>
    public async Task ProcessPlanRecurringInvoicePaidAsync(Stripe.Invoice invoice, CancellationToken cancellationToken = default)
    {
        var subscriptionId = invoice.Parent?.SubscriptionDetails?.SubscriptionId;
        if (string.IsNullOrWhiteSpace(subscriptionId)) return;
        var local = await _db.OrganizationSubscriptions.SingleOrDefaultAsync(
            s => s.StripeSubscriptionId == subscriptionId, cancellationToken);
        // 事件顺序 B：invoice.paid 先到。
        // 如果 checkout.session.completed 尚未建立本地 subscription，则根据
        // Stripe Subscription metadata 补建 Plan subscription、更新当前 Plan，
        // 并把 PendingPlanChange 标记为 Paid。
        // 如果 checkout.session.completed 已经先完成，local 不为空，下面的补建方法
        // 不会执行；本次只更新订阅状态并写入本地 invoice/payment。
        // invoice.paid may arrive before checkout.session.completed. Recover the
        // local subscription from Stripe metadata instead of dropping the event.
        local ??= await EnsurePlanSubscriptionFromInvoiceAsync(invoice, subscriptionId, cancellationToken);
        if (local == null) return;
        var wasPastDue = local.Status == SubscriptionStatus.PastDue;
        var oldStatus = local.Status;
        var isTrial = local.IsTrial == 1 &&
                      local.TrialEndDate.HasValue &&
                      local.TrialEndDate.Value > DateTime.UtcNow;
        if (!isTrial)
        {
            local.Status = SubscriptionStatus.Active;
            // Keep both trial dates as history; only mark the trial as finished.
            local.IsTrial = 0;
        }
        if (oldStatus == SubscriptionStatus.Trial && local.Status == SubscriptionStatus.Active)
            AddPlanSubscriptionEvent(local.OrganizationId, local.OrganizationSubscriptionId,
                SubscriptionEventTypes.TrialEnded, oldStatus, local.Status, local.PlanId,
                "Stripe Trial ended.");
        AddPlanSubscriptionEvent(local.OrganizationId, local.OrganizationSubscriptionId,
            SubscriptionEventTypes.PaymentReceived, oldStatus, local.Status, local.PlanId,
            "Stripe invoice.paid received.");
        local.LastBilledDate = DateTime.UtcNow;
        if (!wasPastDue)
        {
            var recurringPeriodStart = invoice.PeriodStart == default
                ? local.StartDate.ToUniversalTime()
                : invoice.PeriodStart.ToUniversalTime();
            var recurringPeriodEnd = invoice.PeriodEnd == default
                ? recurringPeriodStart.AddMonths(1)
                : invoice.PeriodEnd.ToUniversalTime();
            if (recurringPeriodEnd <= recurringPeriodStart)
                recurringPeriodEnd = recurringPeriodStart.AddMonths(1);
            local.CurrentPeriodEnd = recurringPeriodEnd;
        }
        local.EndDate = null;
        local.UpdatedAt = DateTime.UtcNow;
        await UpsertPlanInvoiceAndPaymentAsync(invoice, local, cancellationToken);
        await _db.SaveChangesAsync(cancellationToken);
    }

    private async Task<OrganizationSubscription?> EnsurePlanSubscriptionFromInvoiceAsync(
        Stripe.Invoice invoice,
        string subscriptionId,
        CancellationToken cancellationToken)
    {
        // 这是 invoice.paid 先到时的补偿路径。它只在本地找不到相同
        // StripeSubscriptionId 时执行，保证无论 Webhook 顺序如何都不会重复插入。
        var metadata = invoice.Parent?.SubscriptionDetails?.Metadata;
        if (metadata == null ||
            !metadata.TryGetValue("organization_id", out var organizationValue) ||
            !int.TryParse(organizationValue, out var organizationId) ||
            !metadata.TryGetValue("plan_id", out var planValue) ||
            !int.TryParse(planValue, out var planId))
            return null;

        var plan = await _db.Subscriptionplans.SingleOrDefaultAsync(
            p => p.PlanId == planId && p.IsActive, cancellationToken);
        if (plan == null) return null;

        var existing = await _db.OrganizationSubscriptions.SingleOrDefaultAsync(
            s => s.StripeSubscriptionId == subscriptionId, cancellationToken);
        if (existing != null) return existing;

        var now = DateTime.UtcNow;
        var isInitialSubscription = metadata.TryGetValue("is_initial_subscription", out var initialValue) &&
                                    bool.TryParse(initialValue, out var initial) && initial;
        var trialEnd = now.AddDays(30);
        var current = await _db.OrganizationSubscriptions
            .Where(s => s.OrganizationId == organizationId &&
                        (s.Status == SubscriptionStatus.Active || s.Status == SubscriptionStatus.Trial))
            .OrderByDescending(s => s.CreatedAt)
            .FirstOrDefaultAsync(cancellationToken);
        if (current != null)
        {
            current.Status = SubscriptionStatus.Cancelled;
            current.EndDate = now;
            current.AutoRenew = 0;
            current.UpdatedAt = now;
        }

        var subscription = new OrganizationSubscription
        {
            OrganizationId = organizationId,
            PlanId = planId,
            StartDate = now,
            Status = isInitialSubscription ? SubscriptionStatus.Trial : SubscriptionStatus.Active,
            IsTrial = isInitialSubscription ? (sbyte)1 : (sbyte)0,
            TrialStartDate = isInitialSubscription ? now : null,
            TrialEndDate = isInitialSubscription ? trialEnd : null,
            ActivatedAt = isInitialSubscription ? null : now,
            AutoRenew = 1,
            CurrentPeriodEnd = invoice.PeriodEnd == default
                ? now.AddMonths(1)
                : invoice.PeriodEnd.ToUniversalTime(),
            MonthlyPricePerCoach = plan.PricePerCoach,
            StripeSubscriptionId = subscriptionId,
            CancelAtPeriodEnd = false,
            CreatedAt = now
        };
        _db.OrganizationSubscriptions.Add(subscription);

        var organization = await _db.Organizations.SingleOrDefaultAsync(
            o => o.OrganizationId == organizationId, cancellationToken);
        if (organization == null) return null;
        organization.CurrentPlanId = planId;
        organization.UpdatedAt = now;

        var pending = await FindPendingPlanChangeAsync(metadata, organizationId, planId, cancellationToken);
        if (pending != null)
        {
            pending.Status = "Paid";
            pending.StripeSubscriptionId = subscriptionId;
            pending.CompletedAt = now;
        }

        await _db.SaveChangesAsync(cancellationToken);
        return subscription;
    }

    private Task<PendingPlanChange?> FindPendingPlanChangeAsync(
        IReadOnlyDictionary<string, string> metadata,
        int organizationId,
        int planId,
        CancellationToken cancellationToken)
    {
        if (metadata.TryGetValue("pending_plan_change_id", out var pendingValue) &&
            int.TryParse(pendingValue, out var pendingId))
            return _db.PendingPlanChanges.SingleOrDefaultAsync(
                p => p.PendingPlanChangeId == pendingId, cancellationToken);

        return _db.PendingPlanChanges
            .Where(p => p.OrganizationId == organizationId &&
                        p.RequestedPlanId == planId &&
                        p.Status == "PendingPayment")
            .OrderByDescending(p => p.CreatedAt)
            .FirstOrDefaultAsync(cancellationToken);
    }

    private async Task UpsertPlanInvoiceAndPaymentAsync(
        Stripe.Invoice stripeInvoice,
        OrganizationSubscription subscription,
        CancellationToken cancellationToken)
    {
        if (await _db.Invoices.AnyAsync(i => i.StripeInvoiceId == stripeInvoice.Id, cancellationToken))
            return;

        var pending = await _db.PendingPlanChanges
            .Where(p => p.StripeSubscriptionId == subscription.StripeSubscriptionId ||
                        p.RequestedPlanId == subscription.PlanId && p.OrganizationId == subscription.OrganizationId)
            .OrderByDescending(p => p.CreatedAt)
            .FirstOrDefaultAsync(cancellationToken);
        // Keep the historical quantity on the invoice. Pending plan changes
        // already contain the intended snapshot; otherwise read the tenant's
        // current count instead of silently recording 1.
        var coachCount = pending?.CoachCount ??
            Math.Max(1, await _invoices.GetCoachCountAsync(subscription.OrganizationId));
        var amount = stripeInvoice.AmountPaid / 100m;
        var lineItemPeriod = await GetStripeInvoiceLinePeriodAsync(stripeInvoice, cancellationToken);
        var start = lineItemPeriod?.Start ?? (stripeInvoice.PeriodStart == default
            ? subscription.StartDate.ToUniversalTime()
            : stripeInvoice.PeriodStart.ToUniversalTime());
        var end = lineItemPeriod?.End ?? (stripeInvoice.PeriodEnd == default
            ? start.AddMonths(1)
            : stripeInvoice.PeriodEnd.ToUniversalTime());

        // A proration invoice can report the change date for both invoice
        // period fields. In that case use the subscription's actual billing
        // cycle instead of displaying a one-day period.
        if (end <= start)
        {
            end = subscription.CurrentPeriodEnd?.ToUniversalTime() ?? start.AddMonths(1);
            start = end.AddMonths(-1);
        }
        var localInvoice = new PlatformInvoice
        {
            OrganizationId = subscription.OrganizationId,
            OrganizationSubscriptionId = subscription.OrganizationSubscriptionId,
            PlanId = subscription.PlanId,
            BillingPeriodStart = DateOnly.FromDateTime(start),
            BillingPeriodEnd = DateOnly.FromDateTime(end),
            CoachCount = coachCount,
            PricePerCoach = subscription.MonthlyPricePerCoach,
            Subtotal = amount,
            DiscountAmount = 0,
            TotalAmount = amount,
            // 先以 Pending 保存本地 Invoice，再调用 RecordPaymentAsync。
            // PaymentService 会在成功插入 payments 后，把 Invoice 更新为 Paid。
            // 如果这里提前设置为 Paid，PaymentService 会认为账单已经支付，
            // 从而直接抛出异常，导致 payments 记录无法插入。
            // Stripe Invoice 金额为零时不需要再次收款，直接标记为 Paid。
            InvoiceStatus = amount == 0m ? InvoiceStatus.Paid : InvoiceStatus.Pending,
            GeneratedAt = DateTime.UtcNow,
            PaidAt = amount == 0m ? DateTime.UtcNow : null,
            StripeInvoiceId = stripeInvoice.Id
        };
        _db.Invoices.Add(localInvoice);
        await _db.SaveChangesAsync(cancellationToken);
        if (amount == 0m)
            return;
        await _payments.RecordPaymentAsync(
            localInvoice.InvoiceId,
            "Stripe",
            stripeInvoice.Id,
            amount,
            (stripeInvoice.Currency ?? "cad").ToUpperInvariant(),
            $"Stripe subscription invoice {stripeInvoice.Id}",
            cancellationToken: cancellationToken);
    }

    /// <summary>Plan 自动续费失败时暂停本地订阅，阻止继续使用需付费功能。</summary>
    public async Task ProcessPlanRecurringInvoicePaymentFailedAsync(Stripe.Invoice invoice, CancellationToken cancellationToken = default)
    {
        // Stripe 已经确认本次 subscription invoice 付款失败。
        // 这里不重新向 Stripe 收款，也不立即取消 Plan；只把本地状态设为
        // PastDue/Overdue，并给机构 14 天 Grace Period，之后由管理员处理。
        var subscriptionId = invoice.Parent?.SubscriptionDetails?.SubscriptionId;
        if (string.IsNullOrWhiteSpace(subscriptionId)) return;
        var local = await _db.OrganizationSubscriptions.SingleOrDefaultAsync(
            s => s.StripeSubscriptionId == subscriptionId, cancellationToken);
        if (local == null) return;
        var now = DateTime.UtcNow;
        local.Status = SubscriptionStatus.PastDue;
        local.UpdatedAt = now;
        var localInvoice = await _db.Invoices.SingleOrDefaultAsync(
            i => i.StripeInvoiceId == invoice.Id, cancellationToken);
        if (localInvoice == null)
        {
            var start = invoice.PeriodStart == default
                ? (local.CurrentPeriodEnd?.AddMonths(-1) ?? local.StartDate).ToUniversalTime()
                : invoice.PeriodStart.ToUniversalTime();
            var end = invoice.PeriodEnd == default ? start.AddMonths(1) : invoice.PeriodEnd.ToUniversalTime();
            if (end <= start)
                end = start.AddMonths(1);
            var amount = invoice.AmountDue / 100m;
            localInvoice = new PlatformInvoice
            {
                OrganizationId = local.OrganizationId,
                OrganizationSubscriptionId = local.OrganizationSubscriptionId,
                PlanId = local.PlanId,
                BillingPeriodStart = DateOnly.FromDateTime(start),
                BillingPeriodEnd = DateOnly.FromDateTime(end),
                // This invoice is created from the payment-failed webhook, so
                // preserve the coach count that existed when the webhook was
                // handled rather than using a misleading hard-coded value.
                CoachCount = Math.Max(1, await _invoices.GetCoachCountAsync(local.OrganizationId)),
                PricePerCoach = local.MonthlyPricePerCoach,
                Subtotal = amount,
                TotalAmount = amount,
                InvoiceStatus = InvoiceStatus.Overdue,
                GeneratedAt = now,
                StripeInvoiceId = invoice.Id,
                StripeSubscriptionId = subscriptionId,
                PaymentFailedAt = now,
                PastDueSince = now,
                GracePeriodEndDate = now.AddDays(14)
            };
            _db.Invoices.Add(localInvoice);
        }
        else
        {
            localInvoice.InvoiceStatus = InvoiceStatus.Overdue;
            localInvoice.StripeSubscriptionId = subscriptionId;
            localInvoice.PaymentFailedAt = now;
            localInvoice.PastDueSince ??= now;
            localInvoice.GracePeriodEndDate ??= now.AddDays(14);
        }
        await _db.SaveChangesAsync(cancellationToken);
    }

    /// <summary>
    /// 处理 Plan 的 customer.subscription.updated Webhook。
    /// 该事件用于同步 Stripe 的 cancel_at_period_end 状态；它不代表
    /// Plan 已经取消，真正取消必须等待 customer.subscription.deleted。
    /// </summary>
    public async Task ProcessPlanSubscriptionUpdatedAsync(Subscription stripeSubscription, CancellationToken cancellationToken = default)
    {
        var local = await _db.OrganizationSubscriptions.SingleOrDefaultAsync(
            s => s.StripeSubscriptionId == stripeSubscription.Id, cancellationToken);
        if (local == null)
            local = await EnsurePlanSubscriptionFromStripeAsync(stripeSubscription, cancellationToken);
        if (local == null) return;
        var oldStatus = local.Status;
        local.Status = stripeSubscription.Status switch
        {
            "active" => SubscriptionStatus.Active,
            "trialing" => SubscriptionStatus.Trial,
            "canceled" => SubscriptionStatus.Cancelled,
            _ => SubscriptionStatus.Expired
        };
        if (stripeSubscription.Status == "active")
        {
            // Keep TrialStartDate/TrialEndDate as historical data.
            local.IsTrial = 0;
        }
        local.CancelAtPeriodEnd = stripeSubscription.CancelAtPeriodEnd;
        local.AutoRenew = stripeSubscription.CancelAtPeriodEnd ? (sbyte)0 : (sbyte)1;
        var currentPeriodEnd = stripeSubscription.Items?.Data?
            .FirstOrDefault()?.CurrentPeriodEnd;
        // A proration item may end on the plan-change date. Never shorten
        // the existing subscription period because of that intermediate end.
        if (currentPeriodEnd.HasValue &&
            (!local.CurrentPeriodEnd.HasValue || currentPeriodEnd.Value > local.CurrentPeriodEnd.Value))
            local.CurrentPeriodEnd = currentPeriodEnd.Value;
        local.UpdatedAt = DateTime.UtcNow;
        if (oldStatus != local.Status)
        {
            var eventType = oldStatus == SubscriptionStatus.Trial && local.Status == SubscriptionStatus.Active
                ? SubscriptionEventTypes.TrialEnded
                : local.Status == SubscriptionStatus.Cancelled
                    ? SubscriptionEventTypes.Cancelled
                    : SubscriptionEventTypes.PlanChanged;
            AddPlanSubscriptionEvent(local.OrganizationId, local.OrganizationSubscriptionId,
                eventType, oldStatus, local.Status, local.PlanId,
                "Stripe customer.subscription.updated received.");
        }

        // 同步与当前 Stripe Plan 对应的取消请求。这样页面刷新时可以显示
        // “已安排取消”，而不是等待最终 deleted Webhook 才知道请求已生效。
        var cancellationItems = await _db.SubscriptionCancellationRequestItems
            .Include(i => i.Request)
            .Where(i => i.Scope == "Plan" && i.StripeSubscriptionId == stripeSubscription.Id)
            .ToListAsync(cancellationToken);
        foreach (var item in cancellationItems)
        {
            if (stripeSubscription.CancelAtPeriodEnd)
            {
                item.Status = "CancellationRequested";
                item.CancellationRequestedAt ??= DateTime.UtcNow;
                item.Request.Status = "WaitingForPlanWebhook";
                item.Request.LastError = null;
            }
        }

        await _db.SaveChangesAsync(cancellationToken);
    }

    private async Task<OrganizationSubscription?> EnsurePlanSubscriptionFromStripeAsync(
        Subscription stripeSubscription,
        CancellationToken cancellationToken)
    {
        var metadata = stripeSubscription.Metadata;
        if (metadata == null ||
            !metadata.TryGetValue("organization_id", out var organizationValue) ||
            !int.TryParse(organizationValue, out var organizationId) ||
            !metadata.TryGetValue("plan_id", out var planValue) ||
            !int.TryParse(planValue, out var planId))
            return null;

        var plan = await _db.Subscriptionplans.SingleOrDefaultAsync(
            p => p.PlanId == planId && p.IsActive, cancellationToken);
        if (plan == null) return null;

        var existing = await _db.OrganizationSubscriptions.SingleOrDefaultAsync(
            s => s.StripeSubscriptionId == stripeSubscription.Id, cancellationToken);
        if (existing != null) return existing;

        var now = DateTime.UtcNow;
        var isTrial = stripeSubscription.Status == "trialing";
        var subscription = new OrganizationSubscription
        {
            OrganizationId = organizationId,
            PlanId = planId,
            StartDate = now,
            Status = isTrial ? SubscriptionStatus.Trial : SubscriptionStatus.Active,
            IsTrial = isTrial ? (sbyte)1 : (sbyte)0,
            TrialStartDate = isTrial ? now : null,
            TrialEndDate = isTrial ? stripeSubscription.TrialEnd?.ToUniversalTime() : null,
            ActivatedAt = isTrial ? null : now,
            AutoRenew = stripeSubscription.CancelAtPeriodEnd ? (sbyte)0 : (sbyte)1,
            CurrentPeriodEnd = stripeSubscription.Items?.Data?.FirstOrDefault()?.CurrentPeriodEnd,
            MonthlyPricePerCoach = plan.PricePerCoach,
            StripeSubscriptionId = stripeSubscription.Id,
            CancelAtPeriodEnd = stripeSubscription.CancelAtPeriodEnd,
            CreatedAt = now
        };
        _db.OrganizationSubscriptions.Add(subscription);
        var organization = await _db.Organizations.SingleAsync(
            o => o.OrganizationId == organizationId, cancellationToken);
        organization.CurrentPlanId = planId;
        organization.UpdatedAt = now;
        var pendingChange = await FindPendingPlanChangeAsync(
            metadata, organizationId, planId, cancellationToken);
        if (pendingChange != null)
        {
            pendingChange.Status = "Paid";
            pendingChange.StripeSubscriptionId = stripeSubscription.Id;
            pendingChange.CompletedAt = now;
        }
        await _db.SaveChangesAsync(cancellationToken);
        return subscription;
    }

    /// <summary>
    /// 处理 Stripe 删除 Plan Subscription 的确认 Webhook。
    /// 除了更新本地 Plan 状态，还会完成对应的人工取消请求；
    /// 该方法可以安全地重复执行，因为状态更新是幂等的。
    /// </summary>
    public async Task ProcessPlanSubscriptionDeletedAsync(Subscription stripeSubscription, CancellationToken cancellationToken = default)
    {
        var now = DateTime.UtcNow;
        var local = await _db.OrganizationSubscriptions.SingleOrDefaultAsync(
            s => s.StripeSubscriptionId == stripeSubscription.Id, cancellationToken);

        if (local != null)
        {
            // Stripe 已经确认取消后，才修改本地 Plan；不能在管理员点击按钮时提前修改。
            local.Status = SubscriptionStatus.Cancelled;
            local.CancelAtPeriodEnd = false;
            local.AutoRenew = 0;
            local.EndDate ??= now;
            local.UpdatedAt = now;
            AddPlanSubscriptionEvent(local.OrganizationId, local.OrganizationSubscriptionId,
                SubscriptionEventTypes.Cancelled, local.Status, SubscriptionStatus.Cancelled,
                local.PlanId, "Stripe customer.subscription.deleted received.");
        }

        // 一个 Plan 取消请求只对应当前 Stripe Plan Subscription。
        // 如果 Webhook 先到或重复到达，仍然可以正确完成已有请求。
        var cancellationItems = await _db.SubscriptionCancellationRequestItems
            .Include(i => i.Request)
            .Where(i => i.Scope == "Plan" && i.StripeSubscriptionId == stripeSubscription.Id)
            .ToListAsync(cancellationToken);

        foreach (var item in cancellationItems)
        {
            item.Status = "Cancelled";
            item.CancelledAt ??= now;
            item.LastError = null;
            item.Request.Status = "Completed";
            item.Request.CompletedAt ??= now;
            item.Request.LastError = null;
        }

        await _db.SaveChangesAsync(cancellationToken);
    }

	/// <summary>
	/// 处理通用 Add-on 的首次 Checkout 成功事件。
	/// 方法通过 Stripe Checkout metadata 中的 addon_key 找到具体 Add-on，
	/// 验证 Plan eligibility 后创建对应的本地 Add-on Subscription。
	/// </summary>
	public async Task ProcessAddOnCheckoutCompletedAsync(
        Session session,
        CancellationToken cancellationToken = default)
    {
        // 事件顺序 A：checkout.session.completed 先到。
        // 本方法负责首次建立 Add-on subscription。之后 invoice.paid 到达时，
        // 会用 StripeSubscriptionId 找到已有记录，不会重复创建 Add-on subscription。
        if (!session.Metadata.TryGetValue("organization_id", out var rawOrganizationId) ||
            !int.TryParse(rawOrganizationId, out var organizationId) ||
            !session.Metadata.TryGetValue("addon_key", out var addOnKey))
            throw new InvalidOperationException("Stripe add-on session is missing metadata.");

        if (session.PaymentStatus != "paid" && session.Status != "complete")
            return;

        var addOn = await _db.AddOns.SingleOrDefaultAsync(a =>
            a.AddOnKey == addOnKey && a.IsActive, cancellationToken);
        if (addOn == null)
            throw new InvalidOperationException("Stripe add-on does not exist.");

        var planSubscription = await _db.OrganizationSubscriptions
            .Where(s => s.OrganizationId == organizationId &&
                        (s.Status == SubscriptionStatus.Active || s.Status == SubscriptionStatus.Trial))
            .OrderByDescending(s => s.CreatedAt)
            .FirstOrDefaultAsync(cancellationToken);
        if (planSubscription == null || !await _db.PlanAddOnEligibilities.AnyAsync(e =>
                e.PlanId == planSubscription.PlanId && e.AddOnId == addOn.AddOnId && e.IsEligible,
                cancellationToken))
            throw new InvalidOperationException("The organization plan is not eligible for this add-on.");

        var existing = await _db.OrganizationAddOnSubscriptions.SingleOrDefaultAsync(s =>
            s.OrganizationId == organizationId && s.AddOnId == addOn.AddOnId &&
            (s.Status == AddOnStatus.Active || s.Status == AddOnStatus.Trial), cancellationToken);
        if (existing != null)
        {
            await SyncAddOnFeatureSettingAsync(existing, cancellationToken);
            return;
        }

        if (string.IsNullOrWhiteSpace(session.SubscriptionId))
            throw new InvalidOperationException("Stripe checkout session is missing its subscription ID.");

        var existingStripeSubscription = await _db.OrganizationAddOnSubscriptions.AnyAsync(s =>
            s.StripeSubscriptionId == session.SubscriptionId, cancellationToken);
        if (existingStripeSubscription)
            return;

        var now = DateTime.UtcNow;
        var isInitialAddOnSubscription = session.Metadata.TryGetValue(
            "is_initial_addon_subscription", out var addOnInitialValue) &&
            bool.TryParse(addOnInitialValue, out var addOnInitial) && addOnInitial;
        var stripeCurrentPeriodEnd = await GetStripeCurrentPeriodEndAsync(
            session.SubscriptionId,
            cancellationToken);
        var subscription = new OrganizationAddOnSubscription
        {
            OrganizationId = organizationId,
            AddOnId = addOn.AddOnId,
            Status = isInitialAddOnSubscription ? AddOnStatus.Trial : AddOnStatus.Active,
            IsTrial = isInitialAddOnSubscription ? (sbyte)1 : (sbyte)0,
            TrialStartDate = isInitialAddOnSubscription ? now : null,
            TrialEndDate = isInitialAddOnSubscription ? now.AddDays(30) : null,
            StartDate = now,
            // Add-on 按月计费。Trial/Checkout 阶段 Stripe 的 item 周期值
            // 可能为空、等于 StartDate 或尚未同步，因此本地先使用一个月后的日期。
            CurrentPeriodEnd = now.AddMonths(1),
            MonthlyPrice = addOn.MonthlyPrice,
            Currency = addOn.Currency,
            BillingCycle = addOn.BillingCycle,
            AutoRenew = true,
            CancelAtPeriodEnd = false,
            StripeSubscriptionId = session.SubscriptionId,
            CreatedAt = now
        };

        _db.OrganizationAddOnSubscriptions.Add(subscription);
        await _db.SaveChangesAsync(cancellationToken);
        AddAddOnSubscriptionEvent(
            organizationId,
            subscription.OrganizationAddOnSubscriptionId,
            subscription.AddOnId,
            isInitialAddOnSubscription ? SubscriptionEventTypes.TrialStarted : SubscriptionEventTypes.Created,
            null,
            subscription.Status,
            "Created from Stripe add-on checkout.");
        await _db.SaveChangesAsync(cancellationToken);
        await SyncAddOnFeatureSettingAsync(subscription, cancellationToken);
    }

    public async Task ProcessAddOnRecurringInvoicePaidAsync(
        Stripe.Invoice invoice,
        CancellationToken cancellationToken = default)
    {
        var subscriptionId = invoice.Parent?.SubscriptionDetails?.SubscriptionId;
        if (string.IsNullOrWhiteSpace(subscriptionId)) return;

        var local = await _db.OrganizationAddOnSubscriptions.SingleOrDefaultAsync(
            s => s.StripeSubscriptionId == subscriptionId, cancellationToken);
        // 事件顺序 B：invoice.paid 先到。
        // 如果 checkout.session.completed 尚未建立本地 Add-on subscription，
        // 则根据 Stripe Subscription metadata 补建它，然后写入本地 Add-on invoice/payment。
        // 如果 checkout.session.completed 已先完成，local 不为空，补建方法不会执行，
        // 本次只更新状态和账单记录。
        local ??= await EnsureAddOnSubscriptionFromInvoiceAsync(invoice, subscriptionId, cancellationToken);
        if (local == null) return;

        var wasPastDue = local.Status == AddOnStatus.PastDue;
        // The first invoice can arrive while Stripe is still in trialing.
        // Keep Trial until customer.subscription.updated reports active.
        if (local.Status != AddOnStatus.Trial)
            local.Status = AddOnStatus.Active;
        local.CancelledAt = null;
        local.EndDate = null;
        local.UpdatedAt = DateTime.UtcNow;
        if (!wasPastDue && invoice.PeriodEnd != default)
            local.CurrentPeriodEnd = invoice.PeriodEnd;

        await SyncAddOnFeatureSettingAsync(local, cancellationToken);

        await UpsertAddOnInvoiceAsync(invoice, local, "Paid", cancellationToken);
        await _db.SaveChangesAsync(cancellationToken);
    }

    private async Task<OrganizationAddOnSubscription?> EnsureAddOnSubscriptionFromInvoiceAsync(
        Stripe.Invoice invoice,
        string subscriptionId,
        CancellationToken cancellationToken)
    {
        // 这是 invoice.paid 先到时的补偿路径。通过 StripeSubscriptionId 的存在性
        // 保证重复 Webhook 或相反事件顺序都不会重复插入 subscription。
        var metadata = invoice.Parent?.SubscriptionDetails?.Metadata;
        if (metadata == null ||
            !metadata.TryGetValue("organization_id", out var organizationValue) ||
            !int.TryParse(organizationValue, out var organizationId) ||
            !metadata.TryGetValue("addon_key", out var addOnKey))
            return null;

        var addOn = await _db.AddOns.SingleOrDefaultAsync(
            a => a.AddOnKey == addOnKey && a.IsActive, cancellationToken);
        if (addOn == null) return null;

        var planSubscription = await _db.OrganizationSubscriptions
            .Where(s => s.OrganizationId == organizationId &&
                        (s.Status == SubscriptionStatus.Active || s.Status == SubscriptionStatus.Trial))
            .OrderByDescending(s => s.CreatedAt)
            .FirstOrDefaultAsync(cancellationToken);
        if (planSubscription == null || !await _db.PlanAddOnEligibilities.AnyAsync(
                e => e.PlanId == planSubscription.PlanId && e.AddOnId == addOn.AddOnId && e.IsEligible,
                cancellationToken))
            return null;

        var existing = await _db.OrganizationAddOnSubscriptions.SingleOrDefaultAsync(
            s => s.StripeSubscriptionId == subscriptionId, cancellationToken);
        if (existing != null) return existing;

        var now = DateTime.UtcNow;
        var isInitialAddOnSubscription = metadata.TryGetValue(
            "is_initial_addon_subscription", out var initialValue) &&
            bool.TryParse(initialValue, out var initial) && initial;
        var subscription = new OrganizationAddOnSubscription
        {
            OrganizationId = organizationId,
            AddOnId = addOn.AddOnId,
            Status = isInitialAddOnSubscription ? AddOnStatus.Trial : AddOnStatus.Active,
            IsTrial = isInitialAddOnSubscription ? (sbyte)1 : (sbyte)0,
            TrialStartDate = isInitialAddOnSubscription ? now : null,
            TrialEndDate = isInitialAddOnSubscription ? now.AddDays(30) : null,
            StartDate = now,
            CurrentPeriodEnd = invoice.PeriodEnd == default || invoice.PeriodEnd.ToUniversalTime() <= now
                ? now.AddMonths(1)
                : invoice.PeriodEnd.ToUniversalTime(),
            MonthlyPrice = addOn.MonthlyPrice,
            Currency = addOn.Currency,
            BillingCycle = addOn.BillingCycle,
            AutoRenew = true,
            CancelAtPeriodEnd = false,
            StripeSubscriptionId = subscriptionId,
            CreatedAt = now
        };
        _db.OrganizationAddOnSubscriptions.Add(subscription);
        await _db.SaveChangesAsync(cancellationToken);
        await SyncAddOnFeatureSettingAsync(subscription, cancellationToken);
        return subscription;
    }

    /// <summary>
    /// 从 Stripe Subscription Item 读取当前计费周期结束时间。
    /// Stripe 将该时间保存在 Item，而不是顶层 Subscription 对象。
    /// </summary>
    private async Task<DateTime?> GetStripeCurrentPeriodEndAsync(
        string? stripeSubscriptionId,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(stripeSubscriptionId) ||
            string.IsNullOrWhiteSpace(_settings.SecretKey))
            return null;

        StripeConfiguration.ApiKey = _settings.SecretKey;
        var stripeSubscription = await new SubscriptionService().GetAsync(
            stripeSubscriptionId,
            cancellationToken: cancellationToken);

        return stripeSubscription.Items?.Data?
            .FirstOrDefault()?.CurrentPeriodEnd;
    }

    public async Task ProcessAddOnRecurringInvoicePaymentFailedAsync(
        Stripe.Invoice invoice,
        CancellationToken cancellationToken = default)
    {
        // Add-on 的付款失败和 Plan 使用同一套 Stripe webhook 流程。
        // 本地保留 Overdue Invoice 和 14 天 Grace Period；这里不自动取消
        // Stripe Add-on subscription，最终状态仍以 Stripe webhook 为准。
        var subscriptionId = invoice.Parent?.SubscriptionDetails?.SubscriptionId;
        if (string.IsNullOrWhiteSpace(subscriptionId)) return;

        var local = await _db.OrganizationAddOnSubscriptions.SingleOrDefaultAsync(
            s => s.StripeSubscriptionId == subscriptionId, cancellationToken);
        if (local == null) return;

        var now = DateTime.UtcNow;
        local.Status = AddOnStatus.PastDue;
        local.UpdatedAt = now;
        await UpsertAddOnInvoiceAsync(invoice, local, "Failed", cancellationToken);
        var addOnInvoice = await _db.AddOnInvoices.SingleOrDefaultAsync(
            i => i.StripeInvoiceId == invoice.Id, cancellationToken);
        if (addOnInvoice != null)
        {
            addOnInvoice.PastDueSince ??= now;
            addOnInvoice.GracePeriodEndDate ??= now.AddDays(14);
        }
        await _db.SaveChangesAsync(cancellationToken);
        await SyncAddOnFeatureSettingAsync(local, cancellationToken);
    }

    /// <summary>
    /// 创建或更新本地 Add-on Invoice 记录。
    ///
    /// 方法根据 StripeInvoiceId 查找本地记录：
    /// - 如果记录不存在，则插入新的 AddOnInvoice；
    /// - 如果记录已经存在，则更新金额、计费周期和付款状态。
    ///
    /// 采用 Upsert 而不是单纯 Insert，是因为 Stripe Webhook 可能因网络问题
    /// 或未及时收到 2xx 响应而重复发送。同一张 Stripe Invoice 重复到达时，
    /// 本方法会更新原记录，不会创建重复账单，从而保证 Webhook 处理幂等。
    ///
    /// status 通常为 Paid 或 Failed：
    /// - Paid：记录付款时间；
    /// - Failed：记录付款失败时间。
    /// </summary>
    private async Task UpsertAddOnInvoiceAsync(
        Stripe.Invoice stripeInvoice,
        OrganizationAddOnSubscription subscription,
        string status,
        CancellationToken cancellationToken)
    {
        var local = await _db.AddOnInvoices.SingleOrDefaultAsync(
            i => i.StripeInvoiceId == stripeInvoice.Id, cancellationToken);
        var now = DateTime.UtcNow;
        if (local == null)
        {
            local = new AddOnInvoice
            {
                OrganizationId = subscription.OrganizationId,
                OrganizationAddOnSubscriptionId = subscription.OrganizationAddOnSubscriptionId,
                AddOnId = subscription.AddOnId,
                StripeInvoiceId = stripeInvoice.Id,
                StripeSubscriptionId = subscription.StripeSubscriptionId,
                CreatedAt = now
            };
            _db.AddOnInvoices.Add(local);
        }

        local.Amount = stripeInvoice.AmountPaid / 100m;
        local.Currency = (stripeInvoice.Currency ?? subscription.Currency).ToUpperInvariant();
        local.Status = status;
        var lineItemPeriod = await GetStripeInvoiceLinePeriodAsync(stripeInvoice, cancellationToken);
        var billingPeriodStart = lineItemPeriod?.Start ?? (stripeInvoice.PeriodStart == default
            ? (local.BillingPeriodStart ?? subscription.StartDate).ToUniversalTime()
            : stripeInvoice.PeriodStart.ToUniversalTime());
        var billingPeriodEnd = lineItemPeriod?.End ?? (stripeInvoice.PeriodEnd == default
            ? billingPeriodStart.AddMonths(1)
            : stripeInvoice.PeriodEnd.ToUniversalTime());
        if (billingPeriodEnd <= billingPeriodStart)
            billingPeriodEnd = billingPeriodStart.AddMonths(1);
        local.BillingPeriodStart = billingPeriodStart;
        local.BillingPeriodEnd = billingPeriodEnd;
        local.PaidAt = status == "Paid" ? now : local.PaidAt;
        local.PaymentFailedAt = status == "Failed" ? now : local.PaymentFailedAt;
        local.UpdatedAt = now;
        if (status == "Paid")
        {
            var paymentExists = await _db.AddOnPayments.AnyAsync(
                p => p.ProviderTransactionId == stripeInvoice.Id, cancellationToken);
            if (!paymentExists)
            {
                _db.AddOnPayments.Add(new AddOnPayment
                {
                    AddOnInvoice = local,
                    PaymentProvider = "Stripe",
                    ProviderTransactionId = stripeInvoice.Id,
                    Amount = local.Amount,
                    Currency = local.Currency,
                    PaymentStatus = "Succeeded",
                    PaymentDate = now,
                    Notes = $"Stripe add-on invoice {stripeInvoice.Id}"
                });
            }
        }
    }

    private async Task<(DateTime Start, DateTime End)?> GetStripeInvoiceLinePeriodAsync(
        Stripe.Invoice invoice,
        CancellationToken cancellationToken)
    {
        var invoiceWithLines = invoice;
        if (invoice.Lines?.Data == null || invoice.Lines.Data.Count == 0)
        {
            StripeConfiguration.ApiKey = _settings.SecretKey;
            invoiceWithLines = await new Stripe.InvoiceService().GetAsync(
                invoice.Id,
                new InvoiceGetOptions { Expand = new List<string> { "lines.data" } });
        }

        var period = invoiceWithLines.Lines?.Data?
            .Select(line => line.Period)
            .FirstOrDefault(item => item != null);

        if (period == null || period.Start == default || period.End == default)
            return null;

        return (period.Start.ToUniversalTime(), period.End.ToUniversalTime());
    }

    public async Task ProcessAddOnSubscriptionUpdatedAsync(
        Subscription stripeSubscription,
        CancellationToken cancellationToken = default)
    {
        var local = await _db.OrganizationAddOnSubscriptions.SingleOrDefaultAsync(
            s => s.StripeSubscriptionId == stripeSubscription.Id, cancellationToken);
        // customer.subscription.updated can arrive before checkout.session.completed.
        // Reconstruct the local record from Stripe metadata when that happens.
        if (local == null)
            local = await EnsureAddOnSubscriptionFromStripeAsync(stripeSubscription, cancellationToken);
        if (local == null) return;
        var oldStatus = local.Status;

        local.Status = MapStripeSubscriptionStatus(stripeSubscription.Status);
        if (stripeSubscription.Status == "active")
        {
            // Keep Add-on trial dates as historical data; only clear the flag.
            local.IsTrial = 0;
        }
        local.CancelAtPeriodEnd = stripeSubscription.CancelAtPeriodEnd;
        
        // 周期时间保存在 Subscription Item 中。
        var currentPeriodEnd = stripeSubscription.Items?.Data?
            .FirstOrDefault()?.CurrentPeriodEnd;
        if (currentPeriodEnd.HasValue && currentPeriodEnd.Value > DateTime.UtcNow)
        {
            local.CurrentPeriodEnd = currentPeriodEnd.Value;
        }
        else
        {
            // 保证本地 Add-on 周期不会退回到 StartDate 或过去时间。
            local.CurrentPeriodEnd = local.StartDate.AddMonths(1);
        }
        local.UpdatedAt = DateTime.UtcNow;
        if (oldStatus != local.Status)
        {
            var eventType = oldStatus == AddOnStatus.Trial && local.Status == AddOnStatus.Active
                ? SubscriptionEventTypes.TrialEnded
                : local.Status == AddOnStatus.Cancelled
                    ? SubscriptionEventTypes.Cancelled
                    : SubscriptionEventTypes.PlanChanged;
            AddAddOnSubscriptionEvent(local.OrganizationId, local.OrganizationAddOnSubscriptionId,
                local.AddOnId, eventType, oldStatus, local.Status,
                "Stripe add-on customer.subscription.updated received.");
        }

        await _db.SaveChangesAsync(cancellationToken);
        await SyncAddOnFeatureSettingAsync(local, cancellationToken);
    }

    private async Task<OrganizationAddOnSubscription?> EnsureAddOnSubscriptionFromStripeAsync(
        Subscription stripeSubscription,
        CancellationToken cancellationToken)
    {
        var metadata = stripeSubscription.Metadata;
        if (metadata == null ||
            !metadata.TryGetValue("organization_id", out var organizationValue) ||
            !int.TryParse(organizationValue, out var organizationId) ||
            !metadata.TryGetValue("addon_key", out var addOnKey))
            return null;

        var addOn = await _db.AddOns.SingleOrDefaultAsync(
            a => a.AddOnKey == addOnKey && a.IsActive, cancellationToken);
        if (addOn == null) return null;

        var planSubscription = await _db.OrganizationSubscriptions
            .Where(s => s.OrganizationId == organizationId &&
                        (s.Status == SubscriptionStatus.Active || s.Status == SubscriptionStatus.Trial))
            .OrderByDescending(s => s.CreatedAt)
            .FirstOrDefaultAsync(cancellationToken);
        if (planSubscription == null || !await _db.PlanAddOnEligibilities.AnyAsync(
                e => e.PlanId == planSubscription.PlanId && e.AddOnId == addOn.AddOnId && e.IsEligible,
                cancellationToken))
            return null;

        var now = DateTime.UtcNow;
        // Stripe is authoritative for the current state. A trialing event creates
        // a Trial record; an active event creates an already-converted Active record.
        var isTrial = stripeSubscription.Status == "trialing";
        var subscription = new OrganizationAddOnSubscription
        {
            OrganizationId = organizationId,
            AddOnId = addOn.AddOnId,
            Status = isTrial ? AddOnStatus.Trial : AddOnStatus.Active,
            IsTrial = isTrial ? (sbyte)1 : (sbyte)0,
            TrialStartDate = isTrial ? now : null,
            TrialEndDate = isTrial ? stripeSubscription.TrialEnd?.ToUniversalTime() : null,
            StartDate = now,
            CurrentPeriodEnd = stripeSubscription.Items?.Data?.FirstOrDefault()?.CurrentPeriodEnd,
            MonthlyPrice = addOn.MonthlyPrice,
            Currency = addOn.Currency,
            BillingCycle = addOn.BillingCycle,
            AutoRenew = !stripeSubscription.CancelAtPeriodEnd,
            CancelAtPeriodEnd = stripeSubscription.CancelAtPeriodEnd,
            StripeSubscriptionId = stripeSubscription.Id,
            CreatedAt = now
        };
        _db.OrganizationAddOnSubscriptions.Add(subscription);
        await _db.SaveChangesAsync(cancellationToken);
        return subscription;
    }

    /// <summary>
    /// 处理 Stripe 的 Add-on customer.subscription.deleted Webhook。
    ///
    /// 该事件表示 Stripe 已经确认 Add-on 被取消。方法会同步更新本地
    /// Add-on 订阅和当前 Add-on 的取消流程明细。每条请求只对应一个 Add-on，
    /// 不判断机构其他 Add-on 的状态。
    /// </summary>
    public async Task ProcessAddOnSubscriptionDeletedAsync(
        Subscription stripeSubscription,
        CancellationToken cancellationToken = default)
    {
        // Stripe 的 customer.subscription.deleted 是 Add-on 真正取消的确认；
        // 在收到这个 Webhook 之前，不能把本地 Add-on 当作已取消。
        var local = await _db.OrganizationAddOnSubscriptions.SingleOrDefaultAsync(
            s => s.StripeSubscriptionId == stripeSubscription.Id, cancellationToken);

        var now = DateTime.UtcNow;
        if (local != null)
        {
            local.Status = AddOnStatus.Cancelled;
            local.AutoRenew = false;
            local.CancelAtPeriodEnd = false;
            local.CancelledAt ??= now;
            local.EndDate ??= now;
            local.UpdatedAt = now;
            AddAddOnSubscriptionEvent(local.OrganizationId, local.OrganizationAddOnSubscriptionId,
                local.AddOnId, SubscriptionEventTypes.Cancelled, local.Status,
                AddOnStatus.Cancelled, "Stripe add-on customer.subscription.deleted received.");
        }

        await _db.SaveChangesAsync(cancellationToken);
        if (local != null)
        {
            await SyncAddOnFeatureSettingAsync(local, cancellationToken);
        }

        // Webhook 可能重复到达，因此更新使用幂等查询；已经是 Cancelled 时不重复创建记录。
        var cancellationItems = await _db.SubscriptionCancellationRequestItems
            .Include(i => i.Request)
            .Where(i => i.Scope == "AddOn" && i.StripeSubscriptionId == stripeSubscription.Id)
            .ToListAsync(cancellationToken);

        foreach (var item in cancellationItems)
        {
            // 同一个 Stripe Webhook 可能被重复投递；重复处理只会覆盖相同状态，
            // 不会创建新的取消请求或重复产生本地取消记录。
            item.Status = "Cancelled";
            item.CancelledAt ??= now;
            item.LastError = null;

            // 当前请求只对应这个 Add-on；收到它的 deleted Webhook 后，
            // 立即完成当前请求，不检查机构其他 Add-on。
            item.Request.Status = "Completed";
            item.Request.AddOnsCompletedAt ??= now;
            item.Request.CompletedAt ??= now;
        }

        await _db.SaveChangesAsync(cancellationToken);
    }

    /// <summary>
    /// Synchronizes the Platform-owned Add-on Feature entitlement.
    /// The setting is keyed by OrganizationID + FeatureID, so repeated Stripe
    /// webhooks and multiple historical subscriptions remain idempotent.
    /// </summary>
    private async Task SyncAddOnFeatureSettingAsync(
        OrganizationAddOnSubscription subscription,
        CancellationToken cancellationToken)
    {
        var featureId = await _db.AddOns
            .Where(addOn => addOn.AddOnId == subscription.AddOnId)
            .Select(addOn => (int?)addOn.FeatureId)
            .SingleOrDefaultAsync(cancellationToken);

        if (!featureId.HasValue)
        {
            throw new InvalidOperationException(
                $"Add-on {subscription.AddOnId} does not map to a Feature.");
        }

        var now = DateTime.UtcNow;
        var hasUsableSubscription = await _db.OrganizationAddOnSubscriptions.AnyAsync(
            candidate => candidate.OrganizationId == subscription.OrganizationId &&
                         candidate.AddOnId == subscription.AddOnId &&
                         (candidate.Status == AddOnStatus.Active ||
                          candidate.Status == AddOnStatus.Trial ||
                          candidate.Status == AddOnStatus.Grace ||
                          (candidate.Status == AddOnStatus.PastDue &&
                           _db.AddOnInvoices.Any(invoice =>
                               invoice.OrganizationAddOnSubscriptionId ==
                                   candidate.OrganizationAddOnSubscriptionId &&
                               invoice.GracePeriodEndDate.HasValue &&
                               invoice.GracePeriodEndDate > now))),
            cancellationToken);

        var setting = await _db.OrganizationAddOnFeatureSettings
            .SingleOrDefaultAsync(item =>
                item.OrganizationId == subscription.OrganizationId &&
                item.FeatureId == featureId.Value,
                cancellationToken);

        if (setting == null)
        {
            setting = new OrganizationAddOnFeatureSetting
            {
                OrganizationId = subscription.OrganizationId,
                FeatureId = featureId.Value,
                IsEnabled = hasUsableSubscription,
                UpdatedAt = DateTime.UtcNow
            };
            _db.OrganizationAddOnFeatureSettings.Add(setting);
        }
        else
        {
            setting.IsEnabled = hasUsableSubscription;
            setting.UpdatedAt = DateTime.UtcNow;
        }

        await _db.SaveChangesAsync(cancellationToken);
    }

    private void AddPlanSubscriptionEvent(
        int organizationId,
        int? subscriptionId,
        string eventType,
        string? oldStatus,
        string? newStatus,
        int? planId,
        string reason)
    {
        _db.SubscriptionEvents.Add(new SubscriptionEvent
        {
            OrganizationId = organizationId,
            Scope = "Plan",
            OrganizationSubscriptionId = subscriptionId,
            EventType = eventType,
            OldStatus = oldStatus,
            NewStatus = newStatus,
            NewPlanId = planId,
            EffectiveAt = DateTime.UtcNow,
            CreatedAt = DateTime.UtcNow,
            CreatedBy = "stripe-webhook",
            Reason = reason
        });
    }

    private void AddAddOnSubscriptionEvent(
        int organizationId,
        int? subscriptionId,
        int addOnId,
        string eventType,
        string? oldStatus,
        string? newStatus,
        string reason)
    {
        _db.SubscriptionEvents.Add(new SubscriptionEvent
        {
            OrganizationId = organizationId,
            Scope = "AddOn",
            OrganizationAddOnSubscriptionId = subscriptionId,
            AddOnId = addOnId,
            EventType = eventType,
            OldStatus = oldStatus,
            NewStatus = newStatus,
            EffectiveAt = DateTime.UtcNow,
            CreatedAt = DateTime.UtcNow,
            CreatedBy = "stripe-webhook",
            Reason = reason
        });
    }

    private static string MapStripeSubscriptionStatus(string? status) => status switch
    {
        "active" => AddOnStatus.Active,
        "trialing" => AddOnStatus.Trial,
        "past_due" or "unpaid" => AddOnStatus.PastDue,
        "canceled" or "incomplete_expired" => AddOnStatus.Cancelled,
        _ => AddOnStatus.PastDue
    };

    public Event VerifyWebhook(string payload, string signature)
    {
        if (string.IsNullOrWhiteSpace(_settings.WebhookSecret)) throw new InvalidOperationException("Stripe webhook is not configured.");
        return EventUtility.ConstructEvent(payload, signature, _settings.WebhookSecret);
    }

    public async Task<string?> GetCheckoutUrlAsync(string sessionId, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(_settings.SecretKey)) return null;
        StripeConfiguration.ApiKey = _settings.SecretKey;
        return (await new SessionService().GetAsync(sessionId, cancellationToken: cancellationToken)).Url;
    }

    /// <summary>
    /// Cancels a Stripe Subscription either immediately or at the end of the
    /// current paid period. The local subscription is updated by the Stripe
    /// subscription webhook, so Stripe remains the source of truth.
    /// </summary>
    public async Task CancelStripeSubscriptionAsync(
        string stripeSubscriptionId,
        bool immediately,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(stripeSubscriptionId)) return;
        if (string.IsNullOrWhiteSpace(_settings.SecretKey))
            throw new InvalidOperationException("Stripe payments are not configured. Please contact support.");

        StripeConfiguration.ApiKey = _settings.SecretKey;
        var service = new SubscriptionService();
        if (immediately)
        {
            await service.CancelAsync(stripeSubscriptionId, cancellationToken: cancellationToken);
            return;
        }

        await service.UpdateAsync(
            stripeSubscriptionId,
            new SubscriptionUpdateOptions { CancelAtPeriodEnd = true },
            cancellationToken: cancellationToken);
    }
}
