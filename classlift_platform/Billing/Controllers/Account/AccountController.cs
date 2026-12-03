using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Billing.Data;
using Microsoft.EntityFrameworkCore;

namespace Billing.Controllers;

[AllowAnonymous]
public class AccountController : Controller
{
    private readonly SignInManager<IdentityUser> _signInManager;
    private readonly UserManager<IdentityUser>? _userManager;
    private readonly BillingDbContext? _context;

    public AccountController(
        SignInManager<IdentityUser> signInManager,
        UserManager<IdentityUser>? userManager = null,
        BillingDbContext? context = null)
    {
        _signInManager = signInManager;
        _userManager = userManager;
        _context = context;
    }

    [HttpGet]
    public IActionResult Login()
    {
        return View();
    }

    [HttpPost]
    public async Task<IActionResult> Login(string email, string password)
    {
        var result = await _signInManager.PasswordSignInAsync(
            email,
            password,
            isPersistent: true,
            lockoutOnFailure: false);

        if (result.Succeeded)
        {
            var user = _userManager == null ? null : await _userManager.FindByEmailAsync(email);
            if (user != null && await _userManager!.IsInRoleAsync(user, "OrganizationAdmin") &&
                !await _userManager.IsInRoleAsync(user, "Admin"))
            {
                var organizationId = await _context!.OrganizationAdmins
                    .Where(admin => admin.UserId == user.Id && admin.IsActive)
                    .Select(admin => (int?)admin.OrganizationId)
                    .FirstOrDefaultAsync();

                var organizationIsActive = organizationId.HasValue &&
                    await _context.Organizations.AnyAsync(organization =>
                        organization.OrganizationId == organizationId.Value &&
                        organization.IsActive == true &&
                        organization.Tenantregistries.Any(tenant => tenant.IsActive));

                if (!organizationIsActive)
                {
                    await _signInManager.SignOutAsync();
                    ViewBag.Error = "Your organization account is currently unavailable. Please contact ClassLift Support at support@classlift.ca.";
                    return View();
                }

                return RedirectToAction("Plan", "OrganizationPlan");
            }

            return RedirectToAction("Index", "Dashboard");
        }

        ViewBag.Error = "Invalid login.";
        return View();
    }

    [HttpGet]
    public IActionResult AccessDenied(string? returnUrl = null)
    {
        ViewBag.ReturnUrl = returnUrl;
        return View();
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Logout()
    {
        await _signInManager.SignOutAsync();
        return RedirectToAction("Login");
    }
}
