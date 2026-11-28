using Billing.Data;
using Billing.Services.Billing;
using Billing.Services.Integrations;
using Stripe;
using Billing.ViewModels;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Authorization;
using Billing.Services.Notifications;
using System.Security.Claims;

namespace Billing.Controllers
{
    [Authorize(Roles = "Admin")]
    [Route("[controller]")]
    public class SubscriptionsController : Controller
    {
        private readonly BillingDbContext _context;
        private readonly StripeService _stripe;
        private readonly EmailService _emailService;

        public SubscriptionsController(
            BillingDbContext context,
            StripeService stripe,
            EmailService emailService)
        {
            _context = context;
            _stripe = stripe;
            _emailService = emailService;
        }

        [HttpGet("ChangePlan/{organizationId:int}")]
        public async Task<IActionResult> ChangePlan(int organizationId)
        {
            var organization = await _context.Organizations
                .Include(o => o.CurrentPlan)
                .FirstOrDefaultAsync(o => o.OrganizationId == organizationId);

            if (organization == null)
                return NotFound();

            var plans = await _context.Subscriptionplans
                .Where(p => p.IsActive)
                .OrderBy(p => p.PricePerCoach)
                .ThenBy(p => p.PlanName)
                .ToListAsync();

            var model = new ChangePlanViewModel
            {
                OrganizationId = organization.OrganizationId,
                OrganizationName = organization.OrganizationName,
                CurrentPlanId = organization.CurrentPlanId,
                CurrentPlanName = organization.CurrentPlan?.PlanName,
                Plans = plans.Select(p => new SelectListItem
                {
                    Value = p.PlanId.ToString(),
                    Text = $"{p.PlanName} - {p.PricePerCoach:C}/coach"
                }).ToList()
            };

            return View(model);
        }

        [HttpPost("CheckoutPlan")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> CheckoutPlan(ChangePlanViewModel model, CancellationToken cancellationToken)
        {
            try
            {
                // 后台协助流程：ClassLift 管理员只负责选择机构和目标 Plan，
                // 不接触也不输入机构的信用卡信息。
                var organizationAdmin = await _context.OrganizationAdmins
                    .Where(a => a.OrganizationId == model.OrganizationId && a.IsActive)
                    .OrderBy(a => a.CreatedAt)
                    .FirstOrDefaultAsync(cancellationToken);
                if (organizationAdmin == null)
                    throw new InvalidOperationException("This organization does not have an active organization administrator.");

                var adminUser = await _context.Users
                    .SingleOrDefaultAsync(u => u.Id == organizationAdmin.UserId, cancellationToken);
                if (adminUser == null || string.IsNullOrWhiteSpace(adminUser.Email))
                    throw new InvalidOperationException("The organization administrator does not have a valid email address.");

                var classLiftAdminUserId = User.FindFirstValue(ClaimTypes.NameIdentifier);
                // 创建 Stripe Checkout 后，Stripe 会把付款链接交给机构管理员。
                // 本地 Plan 不在这里直接激活，最终状态由 Stripe Webhook 决定。
                var url = await _stripe.CreatePlanCheckoutSessionAsync(
                    model.OrganizationId, model.NewPlanId, classLiftAdminUserId, cancellationToken);

                var organization = await _context.Organizations
                    .AsNoTracking()
                    .SingleAsync(o => o.OrganizationId == model.OrganizationId, cancellationToken);
                var plan = await _context.Subscriptionplans
                    .AsNoTracking()
                    .SingleAsync(p => p.PlanId == model.NewPlanId, cancellationToken);

                await _emailService.SendEmailAsync(
                    adminUser.Email,
                    $"ClassLift payment required for {organization.OrganizationName}",
                    $"<h2>Plan payment required</h2>" +
                    $"<p>ClassLift has prepared a payment for <strong>{System.Net.WebUtility.HtmlEncode(organization.OrganizationName)}</strong>.</p>" +
                    $"<p>Plan: <strong>{System.Net.WebUtility.HtmlEncode(plan.PlanName)}</strong></p>" +
                    $"<p>Please open the secure Stripe Checkout link below and complete the payment yourself:</p>" +
                    $"<p><a href='{System.Net.WebUtility.HtmlEncode(url)}'>Complete Plan payment</a></p>" +
                    $"<p>If you did not expect this request, contact ClassLift support.</p>");

                // 邮件发送成功只代表付款链接已发出，不代表付款已经完成。
                TempData["Success"] = $"The payment link was sent to {adminUser.Email}. The organization administrator must complete the payment.";
                return RedirectToAction(nameof(ChangePlan), new { organizationId = model.OrganizationId });
            }
            catch (InvalidOperationException ex)
            {
                TempData["Error"] = ex.Message;
                return RedirectToAction(nameof(ChangePlan), new { organizationId = model.OrganizationId });
            }
            catch (StripeException)
            {
                TempData["Error"] = "Stripe could not create the subscription checkout. Please try again.";
                return RedirectToAction(nameof(ChangePlan), new { organizationId = model.OrganizationId });
            }
        }
    }
}
