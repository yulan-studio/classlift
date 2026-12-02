using Billing.Configuration;
using Billing.Data;
using Billing.Services.Integrations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Stripe;

namespace Billing.Controllers;

[Authorize(Policy = OrganizationAuthorization.Policy)]
[Route("organization")]
public sealed class OrganizationInvoiceController : Controller
{
    private readonly BillingDbContext _context;
    private readonly StripeService _stripe;

    public OrganizationInvoiceController(BillingDbContext context, StripeService stripe)
    {
        _context = context;
        _stripe = stripe;
    }

    [HttpGet("invoice/{id:int}")]
    public async Task<IActionResult> Invoice(int id, CancellationToken cancellationToken)
    {
        var invoice = await _context.Invoices
            .Include(i => i.Plan)
            .Include(i => i.Payments)
            .FirstOrDefaultAsync(i => i.InvoiceId == id, cancellationToken);
        if (invoice == null) return NotFound();

        if (!await OrganizationAuthorization.HasAccessAsync(
                _context, User, invoice.OrganizationId, cancellationToken))
            return Forbid();

        return View("~/Views/Organization/Invoice/Index.cshtml", invoice);
    }

    [HttpPost("invoice/{id:int}/pay")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> PayInvoice(int id, CancellationToken cancellationToken)
    {
        var invoice = await _context.Invoices
            .FirstOrDefaultAsync(i => i.InvoiceId == id, cancellationToken);
        if (invoice == null) return NotFound();
        if (!await OrganizationAuthorization.HasAccessAsync(
                _context, User, invoice.OrganizationId, cancellationToken))
            return Forbid();

        try
        {
            var checkoutUrl = await _stripe.CreatePlanInvoiceCheckoutSessionAsync(invoice, cancellationToken);
            return Redirect(checkoutUrl);
        }
        catch (InvalidOperationException ex)
        {
            TempData["Error"] = ex.Message;
        }
        catch (StripeException)
        {
            TempData["Error"] = "Stripe could not create the payment session. Please try again or contact support.";
        }

        return RedirectToAction(nameof(Invoice), new { id });
    }
}
