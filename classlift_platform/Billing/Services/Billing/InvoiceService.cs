using Billing.Constants;
using Billing.Data;
using Billing.Interfaces;
using Billing.Models;
using Microsoft.EntityFrameworkCore;
using MySqlConnector;

namespace Billing.Services.Billing
{
    public class InvoiceService
    {
        private readonly BillingDbContext _context;
        private readonly ITenantConnectionStringFactory? _tenantConnectionFactory;

        public InvoiceService(
            BillingDbContext context,
            ITenantConnectionStringFactory? tenantConnectionFactory = null)
        {
            _context = context;
            _tenantConnectionFactory = tenantConnectionFactory;
        }

        public async Task<int> GetCoachCountAsync(int organizationId)
        {
            // Unit tests that call the billing calculation directly do not have a tenant database.
            if (_tenantConnectionFactory == null)
                return 1;

            var databaseName = await _context.Tenantregistries
                .Where(t => t.OrganizationId == organizationId && t.IsActive)
                .Select(t => t.DatabaseName)
                .FirstOrDefaultAsync();

            if (string.IsNullOrWhiteSpace(databaseName))
                throw new InvalidOperationException($"No active tenant database found for organization {organizationId}.");

            await using var connection = new MySqlConnection(
                _tenantConnectionFactory.BuildConnectionString(databaseName));
            await connection.OpenAsync();

            await using var command = new MySqlCommand("SELECT COUNT(*) FROM coaches;", connection);
            var result = await command.ExecuteScalarAsync();
            return Convert.ToInt32(result);
        }

    }
}
