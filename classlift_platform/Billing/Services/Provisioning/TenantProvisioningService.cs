using Billing.Constants;
using Billing.Data;
using Billing.Interfaces;
using Billing.Models;
using Billing.ViewModels;
using Microsoft.EntityFrameworkCore;
using MySqlConnector;
using System.Text.RegularExpressions;

namespace Billing.Services.Provisioning
{
    public class TenantProvisioningService
    {
        private readonly BillingDbContext _context;
        private readonly IConfiguration _configuration;
        private readonly IDatabaseProvisioner _databaseProvisioner;
        private readonly ITenantSchemaService _tenantSchemaService;
        private readonly ITenantSeedService _tenantSeedService;
        private readonly ITenantConnectionStringFactory _tenantConnectionFactory;
        private readonly ITenantIdentitySeeder _tenantIdentitySeeder;

        public TenantProvisioningService(
            BillingDbContext context,
            IConfiguration configuration,
            IDatabaseProvisioner databaseProvisioner,
            ITenantSchemaService tenantSchemaService,
            ITenantSeedService tenantSeedService,
            ITenantConnectionStringFactory tenantConnectionFactory,
            ITenantIdentitySeeder tenantIdentitySeeder)
        {
            _context = context;
            _configuration = configuration;
            _databaseProvisioner = databaseProvisioner;
            _tenantSchemaService = tenantSchemaService;
            _tenantSeedService = tenantSeedService;
            _tenantConnectionFactory = tenantConnectionFactory;
            _tenantIdentitySeeder = tenantIdentitySeeder;
        }

        public async Task SeedSharedAccountsAsync(Organization organization)
        {
            var tenant = await _context.Tenantregistries
                .FirstAsync(t => t.OrganizationId == organization.OrganizationId);

            var adminEmail = _configuration["TenantAdmin:Email"];
            var adminPassword = _configuration["TenantAdmin:Password"];
            var staffEmail = _configuration["TenantStaff:Email"];
            var staffPassword = _configuration["TenantStaff:Password"];

            if (string.IsNullOrWhiteSpace(adminEmail) &&
                string.IsNullOrWhiteSpace(adminPassword) &&
                string.IsNullOrWhiteSpace(staffEmail) &&
                string.IsNullOrWhiteSpace(staffPassword))
                return;

            EnsureComplete("shared tenant admin configuration", adminEmail, adminPassword);
            EnsureComplete("shared tenant staff configuration", staffEmail, staffPassword);

            var connectionString = _tenantConnectionFactory.BuildConnectionString(tenant.DatabaseName);
            await _tenantIdentitySeeder.SeedUserAsync(connectionString, adminEmail!, adminPassword!, "Admin");
            await _tenantIdentitySeeder.SeedUserAsync(connectionString, staffEmail!, staffPassword!, "Staff");
        }


       


        public async Task<Organization> CreateOrganizationAsync(
            CreateOrganizationViewModel model,
            string createdBy = "admin",
            bool tenantIsActive = true)
        {

            // 1. Create Organization (billing database)
            var plan = await _context.Subscriptionplans
                .FirstOrDefaultAsync(p => p.PlanId == model.PlanId && p.IsActive);

            if (plan == null)
                throw new Exception("Selected plan not found or inactive.");

            var exists = await _context.Organizations
                .AnyAsync(o => o.OrganizationName == model.OrganizationName);

            if (exists)
                throw new Exception("Organization name already exists.");

            using var transaction = await _context.Database.BeginTransactionAsync();

            try
            {
                var organization = new Organization
                {
                    OrganizationName = model.OrganizationName,
                    ContactName = model.ContactName,
                    ContactEmail = model.ContactEmail,
                    ContactPhone = model.ContactPhone,
                    // 机构创建时只创建 Organization 和 tenant database。
                    // Plan Trial 会在机构选择 Plan 并完成 Stripe Checkout 时创建，
                    // 因此这里不能提前写入本地 Trial subscription。
                    CurrentPlanId = null,
                    IsActive = true,
                    CreatedAt = DateTime.UtcNow,
                    CreatedBy = createdBy
                    
                };

                _context.Organizations.Add(organization);
                await _context.SaveChangesAsync();

                // 保存管理员选择的初始 Plan，但不创建正式 subscription、invoice
                // 或 CurrentPlan。付款成功后由 Stripe webhook 完成正式激活。
                _context.PendingPlanChanges.Add(new PendingPlanChange
                {
                    OrganizationId = organization.OrganizationId,
                    RequestedPlanId = model.PlanId,
                    CoachCount = 0,
                    MonthlyAmount = 0m,
                    Status = "PlanSelected",
                    CreatedAt = DateTime.UtcNow,
                    ExpiresAt = DateTime.UtcNow.AddDays(30)
                });
                await _context.SaveChangesAsync();

                // 2. Generate database name

                var databaseName = GenerateDatabaseName(model.Subdomain);

                await _databaseProvisioner.CreateDatabaseAsync(databaseName);

                // 3. Build tenant connection string

                //var connectionString = BuildServerConnectionString(databaseName);
                var connectionString = _tenantConnectionFactory.BuildConnectionString(databaseName);


                await _tenantSchemaService.InitializeSchemaAsync(connectionString);

                //await _tenantSeedService.SeedAsync(connectionString);


                // 4. Save TenantRegistry
                var tenant = new Tenantregistry
                {
                    OrganizationId = organization.OrganizationId,
                    DatabaseName = databaseName,
                    //ConnectionString = connectionString,
                    Subdomain = model.Subdomain,
                    IsActive = tenantIsActive,
                    CreatedAt = DateTime.UtcNow
                };

                _context.Tenantregistries.Add(tenant);

                await _context.SaveChangesAsync();
                await transaction.CommitAsync();

                return organization;
            }
            catch
            {
                await transaction.RollbackAsync();
                throw;
            }
        }

        private static string GenerateDatabaseName(string subdomain)
        {
            
            var safe = subdomain.Trim().ToLower();

            safe = Regex.Replace(safe, @"[^a-z0-9]+", "_");
            safe = Regex.Replace(safe, @"_+", "_");
            safe = safe.Trim('_');

            return $"classlift_{safe}";
        }

        private static void EnsureComplete(string source, params string?[] values)
        {
            if (values.Any(string.IsNullOrWhiteSpace))
                throw new InvalidOperationException($"{source} requires both email and password settings.");
        }
    }
}
