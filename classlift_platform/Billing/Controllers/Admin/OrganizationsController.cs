using Billing.Data;
using Billing.Services.Provisioning;
using Billing.ViewModels;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using Billing.Constants;
using Billing.Services.Billing;

namespace Billing.Controllers
{
    [Route("[controller]")]
    public class OrganizationsController : Controller
    {
        private readonly BillingDbContext _context;
        private readonly TenantProvisioningService _tenantProvisioningService;
        private readonly OrganizationService _organizationService;
        private readonly InvoiceService _invoices;

        public OrganizationsController(BillingDbContext context,
                                       TenantProvisioningService tenantProvisioningService,
                                       OrganizationService organizationService,
                                       InvoiceService invoices)
        {
            _context = context;
            _tenantProvisioningService = tenantProvisioningService;
            _organizationService = organizationService;
            _invoices = invoices;
        }

        [HttpPost("CancelAddOn/{organizationId:int}/{subscriptionId:int}")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> CancelAddOn(
            int organizationId,
            int subscriptionId,
            string? reason,
            CancellationToken cancellationToken)
        {
            try
            {
                // ClassLift 管理员与机构管理员使用相同的周期结束取消规则。
                await _organizationService.RequestOrganizationAddOnCancellationAsync(
                    organizationId, subscriptionId, cancellationToken);
                TempData["Success"] = "This Add-on will be cancelled at the end of the current billing period.";
            }
            catch (InvalidOperationException ex)
            {
                TempData["Error"] = ex.Message;
            }

            return RedirectToAction(nameof(Details), new { id = organizationId });
        }

        [HttpPost("CancelPlan/{organizationId:int}")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> CancelPlan(
            int organizationId,
            string? reason,
            CancellationToken cancellationToken)
        {
            try
            {
                // ClassLift 管理员与机构管理员使用相同的周期结束取消规则。
                await _organizationService.RequestOrganizationCancellationAsync(
                    organizationId, cancellationToken);
                TempData["Success"] = "Plan cancellation scheduled for the end of the current billing period. Add-ons are managed separately.";
            }
            catch (InvalidOperationException ex)
            {
                TempData["Error"] = ex.Message;
            }

            return RedirectToAction(nameof(Details), new { id = organizationId });
        }

        [HttpPost("Delete/{id:int}")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Delete(int id)
        {
            try
            {
                var now = DateTime.UtcNow;
                var eligible = await _context.Organizations
                    .Where(o => o.OrganizationId == id && o.IsActive == false)
                    .Where(o => o.Tenantregistries.Any(t => !t.IsActive))
                    .Where(o => o.OrganizationSubscriptions.Any(s => s.Status == SubscriptionStatus.Cancelled) ||
                                (o.CreatedBy == "public-signup" && !o.OrganizationSubscriptions.Any() &&
                                 o.Tenantregistries.Any(t => t.EmailVerificationTokenHash == null ||
                                                             t.EmailVerificationExpiresAt == null ||
                                                             t.EmailVerificationExpiresAt <= now)))
                    .AnyAsync();

                if (!eligible)
                    throw new InvalidOperationException(
                        "Organization must be inactive, have an inactive tenant registry, and have a cancelled subscription before it can be deleted.");

                await _organizationService.DeleteOrganizationAsync(id);
                TempData["Success"] = "Organization deleted successfully.";
            }
            catch (InvalidOperationException ex)
            {
                TempData["Error"] = ex.Message;
            }

            return RedirectToAction(nameof(Index));
        }

        [HttpPost("BulkDelete")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> BulkDelete(List<int> organizationIds)
        {
            if (organizationIds.Count == 0)
            {
                TempData["Error"] = "Select at least one cancelled registration.";
                return RedirectToAction(nameof(Index));
            }

            var deleted = 0;
            try
            {
                var now = DateTime.UtcNow;
                foreach (var organizationId in organizationIds.Distinct())
                {
                    var eligible = await _context.Organizations
                        .Where(o => o.OrganizationId == organizationId && o.IsActive == false)
                        .Where(o => o.Tenantregistries.Any(t => !t.IsActive))
                        .Where(o => o.OrganizationSubscriptions.Any(s => s.Status == SubscriptionStatus.Cancelled) ||
                                    (o.CreatedBy == "public-signup" && !o.OrganizationSubscriptions.Any() &&
                                     o.Tenantregistries.Any(t => t.EmailVerificationTokenHash == null ||
                                                                 t.EmailVerificationExpiresAt == null ||
                                                                 t.EmailVerificationExpiresAt <= now)))
                        .AnyAsync();

                    if (!eligible) continue;

                    await _organizationService.DeleteOrganizationAsync(organizationId);
                    deleted++;
                }

                TempData["Success"] = $"Deleted {deleted} cancelled registration(s).";
            }
            catch (Exception ex)
            {
                TempData["Error"] = ex.Message;
            }

            return RedirectToAction(nameof(Index));
        }

        [HttpGet("")]
        public async Task<IActionResult> Index()
        {
            var now = DateTime.UtcNow;
            var organizations = await _context.Organizations
                .Include(o => o.CurrentPlan)
                .Include(o => o.OrganizationSubscriptions
                                .OrderByDescending(s => s.CreatedAt)
                                .Take(1))
                .OrderBy(o => o.OrganizationName)
                .ToListAsync();

            // 只列出 Grace Period 已结束且仍有未付款金额的机构；
            // 逾期订阅不会自动取消，这里提供给 ClassLift 管理员人工处理。
            var gracePeriodExpiredOrganizations = await _context.Invoices
                .Where(i => i.InvoiceStatus == InvoiceStatus.Overdue &&
                            i.TotalAmount > 0 &&
                            i.GracePeriodEndDate != null &&
                            i.GracePeriodEndDate <= now &&
                            i.Organization.IsActive == true)
                .GroupBy(i => new
                {
                    i.OrganizationId,
                    i.Organization.OrganizationName,
                    PlanName = i.OrganizationSubscription!.Plan.PlanName
                })
                .Select(g => new GracePeriodExpiredOrganizationViewModel
                {
                    OrganizationId = g.Key.OrganizationId,
                    OrganizationName = g.Key.OrganizationName,
                    PlanName = g.Key.PlanName,
                    GracePeriodEndDate = g.Max(i => i.GracePeriodEndDate)!.Value,
                    OutstandingAmount = g.Sum(i => i.TotalAmount)
                })
                .OrderBy(i => i.GracePeriodEndDate)
                .ToListAsync();

            var cancelledRegistrations = await _context.Organizations
                .Include(o => o.OrganizationSubscriptions.OrderByDescending(s => s.CreatedAt).Take(1))
                .Include(o => o.Tenantregistries)
                .Where(o => o.IsActive == false)
                .Where(o => o.Tenantregistries.Any(t => !t.IsActive))
                .Where(o => o.OrganizationSubscriptions.Any(s => s.Status == SubscriptionStatus.Cancelled))
                .OrderBy(o => o.OrganizationName)
                .ToListAsync();

            var expiredPublicSignupOrganizations = await _context.Organizations
                .Where(o => o.CreatedBy == "public-signup" &&
                            o.IsActive == false &&
                            o.CreatedAt <= now.AddMonths(-1) &&
                            !o.OrganizationSubscriptions.Any())
                .OrderBy(o => o.OrganizationName)
                .ToListAsync();

            var unverifiedPublicSignupOrganizations = await _context.Organizations
                .Include(o => o.Tenantregistries)
                .Where(o => o.CreatedBy == "public-signup" &&
                            o.Tenantregistries.Any(t => !t.IsActive &&
                                                        !o.OrganizationSubscriptions.Any() &&
                                                        (t.EmailVerificationTokenHash == null ||
                                                         t.EmailVerificationExpiresAt == null ||
                                                         t.EmailVerificationExpiresAt <= now)))
                .OrderBy(o => o.OrganizationName)
                .ToListAsync();

            return View(new OrganizationsIndexViewModel
            {
                Organizations = organizations,
                CancelledRegistrations = cancelledRegistrations,
                GracePeriodExpiredOrganizations = gracePeriodExpiredOrganizations
                ,ExpiredPublicSignupOrganizations = expiredPublicSignupOrganizations
                ,UnverifiedPublicSignupOrganizations = unverifiedPublicSignupOrganizations
            });
        }

        [HttpGet("Details/{id:int}")]
        public async Task<IActionResult> Details(int id)
        {
            var organization = await _context.Organizations
                .Include(o => o.CurrentPlan)
                .FirstOrDefaultAsync(o => o.OrganizationId == id);

            if (organization == null)
                return NotFound();

            var subscriptions = await _context.OrganizationSubscriptions
                .Include(s => s.Plan)
                .Where(s => s.OrganizationId == id)
                .OrderByDescending(s => s.StartDate)
                .ToListAsync();

            var invoices = await _context.Invoices
                .Include(i => i.Plan)
                .Where(i => i.OrganizationId == id)
                .OrderByDescending(i => i.GeneratedAt)
                .ToListAsync();

            var payments = await _context.Payments
                .Include(p => p.Invoice)
                .Where(p => p.Invoice.OrganizationId == id)
                .OrderByDescending(p => p.PaymentDate)
                .ToListAsync();

            var tenant = await _context.Tenantregistries
                .FirstOrDefaultAsync(t => t.OrganizationId == id);

            var addOnSubscriptions = await _context.OrganizationAddOnSubscriptions
                .Include(s => s.AddOn)
                .Where(s => s.OrganizationId == id)
                .OrderByDescending(s => s.CreatedAt)
                .ToListAsync();

            var addOnInvoices = await _context.AddOnInvoices
                .Include(i => i.AddOn)
                .Where(i => i.OrganizationId == id)
                .OrderByDescending(i => i.CreatedAt)
                .ToListAsync();

            var cancellationItems = await _context.SubscriptionCancellationRequestItems
                .Where(i => i.Request.OrganizationId == id &&
                            i.Request.Status != "Completed" &&
                            i.Request.Status != "Failed")
                .ToListAsync();

            var totalRevenue = payments
                .Where(p => p.PaymentStatus == PaymentStatus.Succeeded)
                .Sum(p => p.Amount);

            var coachCount = await _invoices.GetCoachCountAsync(id);

            var model = new OrganizationDetailsViewModel
            {
                Organization = organization,
                Subscriptions = subscriptions,
                Invoices = invoices,
                Payments = payments,
                AddOnSubscriptions = addOnSubscriptions,
                AddOnInvoices = addOnInvoices,
                CancellationItems = cancellationItems,
                Tenant = tenant,
                TotalRevenue = totalRevenue,
                CoachCount = coachCount
            };

            return View(model);
        }


        [HttpGet("Create")]
        public async Task<IActionResult> Create()
        {
            var plans = await _context.Subscriptionplans
                .Where(p => p.IsActive)
                .OrderBy(p => p.PricePerCoach)
                .ThenBy(p => p.PlanName)
                .ToListAsync();

            var model = new CreateOrganizationViewModel
            {
                Plans = plans.Select(p => new SelectListItem
                {
                    Value = p.PlanId.ToString(),
                    Text = $"{p.PlanName} - {p.PricePerCoach:C}/coach"
                }).ToList()
            };

            return View(model);
        }



        [HttpPost("Create")]
        public async Task<IActionResult> Create(CreateOrganizationViewModel model)
        {
            if (model.PlanId <= 0)
                ModelState.AddModelError(nameof(model.PlanId), "Please select a plan.");

            if (!ModelState.IsValid)
            {
                var plans = await _context.Subscriptionplans
                    .Where(p => p.IsActive)
                    .OrderBy(p => p.PricePerCoach)
                    .ThenBy(p => p.PlanName)
                    .ToListAsync();

                model.Plans = plans.Select(p => new SelectListItem
                {
                    Value = p.PlanId.ToString(),
                    Text = $"{p.PlanName} - {p.PricePerCoach:C}/coach"
                }).ToList();

                return View(model);
            }

            try
            {
                var organization = await _tenantProvisioningService
                    // Organizations created by a signed-in ClassLift administrator
                    // already have an approved tenant, so they do not wait for
                    // public-signup email verification before becoming active.
                    .CreateOrganizationAsync(model, createdBy: "platform-admin", tenantIsActive: true);

                await _tenantProvisioningService.SeedSharedAccountsAsync(organization);

                TempData["Success"] = "Organization created successfully.";

                return RedirectToAction(nameof(Details), new { id = organization.OrganizationId });
            }
            catch (Exception ex)
            {
                TempData["Error"] = ex.Message;

                var plans = await _context.Subscriptionplans
                    .Where(p => p.IsActive)
                    .OrderBy(p => p.PricePerCoach)
                    .ThenBy(p => p.PlanName)
                    .ToListAsync();

                model.Plans = plans.Select(p => new SelectListItem
                {
                    Value = p.PlanId.ToString(),
                    Text = $"{p.PlanName} - {p.PricePerCoach:C}/coach"
                }).ToList();

                return View(model);
            }
        }



    }
}
