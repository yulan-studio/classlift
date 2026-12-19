using Billing.Configuration;
using Billing.Data;
using Billing.Interfaces;
using Billing.Services.Billing;
using Billing.Services.Notifications;
using Billing.Services.Provisioning;
using Billing.Services.Integrations;
using Hangfire;
using Hangfire.MySql;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Connections;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Localization;
using Microsoft.AspNetCore.Mvc.Authorization;
using Microsoft.AspNetCore.Mvc.Razor;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using MySqlConnector;
using System.Globalization;
using System.Threading.RateLimiting;




//For api call, determine the environment from the request's host
var builder = WebApplication.CreateBuilder(args);

// Keep authentication cookies, antiforgery tokens, and Identity tokens valid
// across Railway restarts and deployments. Railway mounts a persistent Volume
// at /app/keys for each environment; local development uses a project-local
// folder that must not be committed to source control.
var dataProtectionPath = builder.Environment.IsDevelopment()
    ? Path.Combine(builder.Environment.ContentRootPath, "data-protection-keys")
    : "/app/keys";

Directory.CreateDirectory(dataProtectionPath);

builder.Services
    .AddDataProtection()
    .PersistKeysToFileSystem(new DirectoryInfo(dataProtectionPath))
    .SetApplicationName("ClassLift.Platform");


builder.Services.AddHttpContextAccessor();

//Require authentication globally
builder.Services.AddControllersWithViews(options =>
{
    options.Filters.Add(new AuthorizeFilter(
        ManagementAuthorization.AuthenticatedUserPolicy));
});

builder.Services.Configure<RazorViewEngineOptions>(options =>
{
    options.ViewLocationFormats.Insert(0, "/Views/Admin/{1}/{0}.cshtml");
    options.ViewLocationFormats.Insert(1, "/Views/Organization/{1}/{0}.cshtml");
});



builder.Services.AddDefaultIdentity<IdentityUser>(options =>
{
    options.SignIn.RequireConfirmedAccount = false;
})
.AddRoles<IdentityRole>()
.AddEntityFrameworkStores<BillingDbContext>();

builder.Services.ConfigureApplicationCookie(options =>
{
    options.LoginPath = "/Account/Login";
    options.LogoutPath = "/Account/Logout";
    options.AccessDeniedPath = "/Account/AccessDenied";
});

builder.Services.AddAuthorization();
builder.Services.AddAuthorizationBuilder()
    .AddPolicy(OrganizationAuthorization.Policy, policy =>
        policy.RequireAuthenticatedUser());

// Protect the anonymous signup endpoint before it can create tenant resources.
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddPolicy("public-signup", context =>
        RateLimitPartition.GetFixedWindowLimiter(
            context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 3,
                Window = TimeSpan.FromHours(1),
                QueueLimit = 0,
                AutoReplenishment = true
            }));
});


var port = Environment.GetEnvironmentVariable("PORT") ?? "8080";
builder.WebHost.UseUrls($"http://0.0.0.0:{port}");

var dbHost = builder.Configuration["TenantDatabase:Host"];
var dbPort = builder.Configuration["TenantDatabase:Port"];
var dbUser = builder.Configuration["TenantDatabase:User"];
var dbPassword = builder.Configuration["TenantDatabase:Password"];

Console.WriteLine("DB HOST: " + builder.Configuration["TenantDatabase:Host"]);
Console.WriteLine("DB PORT: " + builder.Configuration["TenantDatabase:Port"]);
Console.WriteLine("DB USER: " + builder.Configuration["TenantDatabase:User"]);

var masterConnectionString = new MySqlConnectionStringBuilder
{
    Server = dbHost,
    Port = uint.Parse(dbPort ?? "3306"),
    Database = "classlift_platform",
    UserID = dbUser,
    Password = dbPassword,
    Pooling = true,
    MinimumPoolSize = 0,
    MaximumPoolSize = 15,
    ConnectionIdleTimeout = 60,
    ConnectionLifeTime = 300,
    ConnectionTimeout = 15
}.ConnectionString;

// Railway currently runs this application against MySQL 8.4.8. Keeping the
// version explicit avoids opening a discovery connection for every DbContext.
var mysqlServerVersion = ServerVersion.Parse(
    builder.Configuration["TenantDatabase:ServerVersion"] ?? "8.4.8-mysql");



builder.Services.AddDbContext<BillingDbContext>(options =>
    options.UseMySql(
        masterConnectionString,
        mysqlServerVersion
    ));


// Add services to the container.
//builder.Services.AddRazorPages();

builder.Services.AddScoped<InvoiceService>();
builder.Services.AddScoped<PaymentService>();
builder.Services.AddScoped<StripeService>();
builder.Services.Configure<StripeSettings>(builder.Configuration.GetSection("Stripe"));
builder.Services.AddScoped<OrganizationService>();
//Register cache
builder.Services.AddMemoryCache();
builder.Services.AddScoped<FeatureAccessService>();
builder.Services.AddScoped<TenantProvisioningService>();
builder.Services.AddScoped<UnverifiedTenantCleanupService>();
builder.Services.AddScoped<PublicSignupExpirationService>();
builder.Services.AddScoped<IDatabaseProvisioner, RailwayDatabaseService>();
builder.Services.AddScoped<ITenantSchemaService, TenantSchemaService>();
builder.Services.AddScoped<ITenantSeedService, TenantSeedService>();
builder.Services.AddScoped<ITenantConnectionStringFactory, TenantConnectionFactory>();
builder.Services.AddScoped<IOrganizationSignupService, OrganizationSignupService>();
builder.Services.AddScoped<ITenantIdentitySeeder, TenantIdentitySeeder>();
builder.Services.AddScoped<StartupAdminSeeder>();

builder.Services.Configure<PlatformAdminOptions>(
    builder.Configuration.GetSection("PlatformAdmin"));

builder.Services.Configure<SmtpSettings>(builder.Configuration.GetSection("SmtpSettings"));

builder.Services.AddTransient<EmailService>();
builder.Services.AddScoped<PlanGracePeriodExpirationService>();



builder.Services.AddHangfire(config =>
    config.UseStorage(
        new MySqlStorage(
            masterConnectionString,
            new MySqlStorageOptions()
        )));

builder.Services.AddHangfireServer(options =>
{
    options.WorkerCount = 2;
});

//Allow CORS from your marketing site only
builder.Services.AddCors(options =>
{
    options.AddPolicy("Classlift", policy =>
    {
        policy.WithOrigins("https://dev.classlift.ca", "https://staging.classlift.ca", "https://classlift.ca")
              //.SetIsOriginAllowedToAllowWildcardSubdomains()
              .AllowAnyHeader()
              .AllowAnyMethod();
    });
});



var app = builder.Build();

// Railway runs this mode as a pre-deploy command. It applies only pending EF
// migrations, then exits before Hangfire jobs, seeders, and the web server start.
if (args.Contains("--migrate", StringComparer.OrdinalIgnoreCase))
{
    await using var migrationScope = app.Services.CreateAsyncScope();
    var dbContext = migrationScope.ServiceProvider
        .GetRequiredService<BillingDbContext>();

    await dbContext.Database.MigrateAsync();
    await migrationScope.ServiceProvider.GetRequiredService<ITenantSchemaService>()
        .MigrateAllTenantsAsync();
    return;
}

// Local/platform-only migration mode. This intentionally does not migrate
// tenant databases and avoids the EF CLI design-time assembly loader.
if (args.Contains("--migrate-platform", StringComparer.OrdinalIgnoreCase))
{
    await using var platformMigrationScope = app.Services.CreateAsyncScope();
    var platformDbContext = platformMigrationScope.ServiceProvider
        .GetRequiredService<BillingDbContext>();

    await platformDbContext.Database.MigrateAsync();
    return;
}

using (var scope = app.Services.CreateScope())
{
    var recurringJobManager =
        scope.ServiceProvider.GetRequiredService<IRecurringJobManager>();

    // MonthlyBillingJob 已被移除。清理旧版本可能已经写入 Hangfire
    // 存储的 recurring job，避免它继续生成重复的本地 Plan Invoice。
    recurringJobManager.RemoveIfExists("monthly-billing");

    // Trial 和正式 Plan 账单由 Stripe Subscription 管理；不再注册本地计费任务。
    recurringJobManager.RemoveIfExists("daily-billing");
    // Dunning 已由 Stripe invoice webhook 和管理员流程取代；清理旧的定时任务。
    recurringJobManager.RemoveIfExists("daily-dunning");

    recurringJobManager.AddOrUpdate<PlanGracePeriodExpirationService>(
        "deactivate-expired-plan-grace-periods",
        service => service.DeactivateExpiredOrganizationsAsync(CancellationToken.None),
        Cron.Daily);

    recurringJobManager.AddOrUpdate<PublicSignupExpirationService>(
        "deactivate-expired-public-signups",
        service => service.DeactivateExpiredOrganizationsAsync(CancellationToken.None),
        Cron.Daily);

}

//Set Culture
var culture = new CultureInfo("en-CA");

app.UseRequestLocalization(new RequestLocalizationOptions
{
    DefaultRequestCulture = new RequestCulture(culture),
    SupportedCultures = new[] { culture },
    SupportedUICultures = new[] { culture }
});

// Configure the HTTP request pipeline.
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error");
    // The default HSTS value is 30 days. You may want to change this for production scenarios, see https://aka.ms/aspnetcore-hsts.
    app.UseHsts();
}

//app.UseHttpsRedirection();
app.UseStaticFiles();

app.UseRouting();

app.UseRateLimiter();

app.UseCors("Classlift");

app.UseAuthentication();
app.UseAuthorization();

using (var scope = app.Services.CreateScope())
{
    var startupAdminSeeder = scope.ServiceProvider.GetRequiredService<StartupAdminSeeder>();
    await startupAdminSeeder.SeedAsync();
}

//Enable to find subdomain, customDomain, so we can find database associated with the tenant
//Need to create database, create tables
//from posted data in portal website -> platform website /api/public/signup (wrong)
//I can't remember why we need this
//app.UseMiddleware<TenantResolutionMiddleware>();

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Dashboard}/{action=Index}/{id?}");



//app.MapRazorPages();



app.Run();
