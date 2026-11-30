using Billing.Data;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Billing.Controllers
{
    [Route("[controller]")]
    public class InvoicesController : Controller
    {
        private readonly BillingDbContext _context;
        public InvoicesController(BillingDbContext context)
        {
            _context = context;
        }

        [HttpGet("")]
        public async Task<IActionResult> Index()
        {
            var invoices = await _context.Invoices
                .Include(i => i.Organization)
                .Include(i => i.Plan)
                .Include(i => i.OrganizationSubscription)
                .OrderByDescending(i => i.GeneratedAt)
                .ToListAsync();

            return View(invoices);
        }

        [HttpGet("Details/{id:int}")]
        public async Task<IActionResult> Details(int id)
        {
            var invoice = await _context.Invoices
                .Include(i => i.Organization)
                .Include(i => i.Plan)
                .Include(i => i.OrganizationSubscription)
                .Include(i => i.Payments)
                .FirstOrDefaultAsync(i => i.InvoiceId == id);

            if (invoice == null)
                return NotFound();

            return View(invoice);
        }

    }
}
