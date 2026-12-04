using Amazon.S3;
using Core.BackendService;
using Core.Contexts;
using Core.ConnectionStrings;
using Core.Email;
using Core.Email.Templates;
using Core.Email.Notifications;
using Core.Interfaces;
using Core.Middleware;
using Core.Models;
using Core.Repositories;
using Core.Services;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
//using System.IdentityModel.Tokens.Jwt;
//using Microsoft.AspNetCore.Authentication.JwtBearer;
//using Microsoft.IdentityModel.Tokens;
//using System.Text;

//using Pomelo.EntityFrameworkCore.MySql;
//using Microsoft.AspNetCore.Mvc;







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
    .SetApplicationName("ClassLift.Management");


var platformConnectionString = MySqlConnectionStringFactory
    .CreateBuilder(builder.Configuration, "classlift_platform")
    .ConnectionString;
var localAppConnectionString = MySqlConnectionStringFactory
    .CreateBuilder(builder.Configuration, "classlift")
    .ConnectionString;
var mySqlServerVersion = new MySqlServerVersion(new Version(8, 0, 0));

//Register the fixed platform BillingDbContext
builder.Services.AddDbContext<BillingDbContext>(options =>
{
    options.UseMySql(
        platformConnectionString,
        mySqlServerVersion);
});

builder.Services.AddScoped<Core.Models.CurrentTenant>();
// FeatureService uses the request-scoped BillingDbContext and supplies the
// effective plan features to TenantResolutionMiddleware.
builder.Services.AddScoped<IFeatureService, FeatureService>();

//It preserves the server, username, password, and other settings while replacing the database name
//AddSingleton creates one instance for the entire application lifetime.
builder.Services.AddSingleton<ITenantConnectionStringFactory, TenantConnectionStringFactory>();

builder.Services.AddDbContext<AppDbContext>(
    (serviceProvider, options) =>
    {
        var currentTenant =
            serviceProvider.GetRequiredService<Core.Models.CurrentTenant>();

       

        if (!currentTenant.IsResolved ||
            string.IsNullOrWhiteSpace(currentTenant.DatabaseName))
        {
            if (!builder.Environment.IsDevelopment())
            {
                throw new InvalidOperationException(
                    "AppDbContext was requested before the tenant was resolved.");
            }

            options.UseMySql(localAppConnectionString, mySqlServerVersion);
            return;
        }


        options.UseMySql(
            currentTenant.ConnectionString,
            mySqlServerVersion);
    });

var port = Environment.GetEnvironmentVariable("PORT") ?? "8080";
builder.WebHost.UseUrls($"http://0.0.0.0:{port}");

builder.Services
    .AddOptions<EmailOptions>()
    .Bind(builder.Configuration.GetSection(EmailOptions.SectionName))
    .ValidateOnStart();
builder.Services.AddSingleton<IValidateOptions<EmailOptions>>(
    new EmailOptionsValidator(builder.Environment.IsProduction()));

if (!builder.Configuration.GetValue<bool>($"{EmailOptions.SectionName}:Enabled"))
{
    builder.Services.AddSingleton<IEmailService, NullEmailService>();
}
else if (!builder.Environment.IsProduction())
{
    // Non-production environments capture messages and never contact an SMTP server.
    builder.Services.AddSingleton<DevelopmentEmailStore>();
    builder.Services.AddSingleton<IEmailService, DevelopmentEmailService>();
}
else
{
    builder.Services.AddTransient<IEmailService, SmtpEmailService>();
}


// Add services to the container.
// Full MVC with Views (HTML pages using Razor).
// Controllers that return both Views & JSON (e.g., hybrid APIs).
builder.Services.AddControllersWithViews();
builder.Services.AddHttpContextAccessor();
builder.Services.AddHttpClient("PlatformApi", (serviceProvider, client) =>
{
    var configuration = serviceProvider.GetRequiredService<IConfiguration>();
    var configuredBaseUrl = configuration["PlatformApi:BaseUrl"];
    var baseUrl = configuredBaseUrl;
    if (string.IsNullOrWhiteSpace(baseUrl))
    {
        var request = serviceProvider.GetRequiredService<IHttpContextAccessor>().HttpContext?.Request;
        baseUrl = request == null ? null : $"{request.Scheme}://{request.Host}";
    }

    if (!string.IsNullOrWhiteSpace(baseUrl))
        client.BaseAddress = new Uri(baseUrl.TrimEnd('/') + "/");
});

// ? Add session services
builder.Services.AddSession(options =>
{
    options.IdleTimeout = TimeSpan.FromMinutes(30); // Session timeout (adjust as needed)
    options.Cookie.HttpOnly = true; // Security: Prevents client-side script from accessing cookies
    options.Cookie.IsEssential = true; // Required for session to work
});




// ? Add distributed memory cache (required for session to work)
builder.Services.AddDistributedMemoryCache();


// Add JWT configuration to the dependency injection container
//builder.Services.Configure<JwtOptions>(builder.Configuration.GetSection("Jwt"));


builder.Services.AddScoped<IUserRepository<User>, UserRepository>();
builder.Services.AddScoped<IUserService, UserService>();
builder.Services.AddSingleton<ITimeZoneService, TimeZoneService>();

// Add UserService
builder.Services.AddScoped<IStaffRepository, StaffRepository>();
builder.Services.AddScoped<IStaffService, StaffService>();



builder.Services.AddScoped<IAdminRepository, AdminRepository>();
builder.Services.AddScoped<IAdminService, AdminService>();


builder.Services.AddScoped<ICoachRepository, CoachRepository>();
builder.Services.AddScoped<ICoachService, CoachService>();

builder.Services.AddScoped<ICoachIncomeRepository, CoachIncomeRepository>();
builder.Services.AddScoped<ICoachIncomeService, CoachIncomeService>();

builder.Services.AddScoped<IChildBalanceRepository, ChildBalanceRepository>();
builder.Services.AddScoped<IChildBalanceService, ChildBalanceService>();


builder.Services.AddScoped<ICourseRepository, CourseRepository>();
builder.Services.AddScoped<ICourseService, CourseService>();

builder.Services.AddScoped<IActivityRepository, ActivityRepository>();
builder.Services.AddScoped<IActivityService, ActivityService>();

builder.Services.AddScoped<IChildService, ChildService>();
builder.Services.AddScoped<IChildRepository, ChildRepository>();

builder.Services.AddScoped<IEmergencyContactService, EmergencyContactService>();
builder.Services.AddScoped<IEmergencyContactRepository, EmergencyContactRepository>();

builder.Services.AddScoped<IParentService, ParentService>();
builder.Services.AddScoped<IParentRepository, ParentRepository>();

builder.Services.AddScoped<IParentChildRepository, ParentChildRepository>();
builder.Services.AddScoped<IParentChildService, ParentChildService>();

builder.Services.AddScoped<ICourseEnrollmentRepository, CourseEnrollmentRepository>();
builder.Services.AddScoped<ICourseEnrollmentService, CourseEnrollmentService>();
builder.Services.AddScoped<IProgressReportDraftService, ProgressReportDraftService>();
builder.Services.AddScoped<IProgressReportDraftRepository, ProgressReportDraftRepository>();
builder.Services.AddScoped<IProgressReportGenerator, TemplateProgressReportGenerator>();

builder.Services.AddScoped<IActivityEnrollmentService, ActivityEnrollmentService>();
builder.Services.AddScoped<IActivityEnrollmentRepository, ActivityEnrollmentRepository>();

builder.Services.AddScoped<IPaymentPackageRepository, PaymentPackageRepository>();
builder.Services.AddScoped<IPaymentPackageService, PaymentPackageService>();

builder.Services.AddScoped<IPaymentRepository, PaymentRepository>();
builder.Services.AddScoped<IPaymentService, PaymentService>();

builder.Services.AddScoped<IFeeRepository, FeeRepository>();
builder.Services.AddScoped<IFeeService, FeeService>();

builder.Services.AddScoped<IChildCalendarRepository, ChildCalendarRepository>();
builder.Services.AddScoped<IChildCalendarService, ChildCalendarService>();



builder.Services.AddScoped<ICityRepository, CityRepository>();
builder.Services.AddScoped<ICityService, CityService>();
builder.Services.AddScoped<IProvinceRepository, ProvinceRepository>();
builder.Services.AddScoped<IProvinceService, ProvinceService>();

builder.Services.AddScoped<ISpecialtyRepository, SpecialtyRepository>();
builder.Services.AddScoped<ISpecialtyService, SpecialtyService>();

builder.Services.AddScoped<ICoachSpecialtyRepository, CoachSpecialtyRepository>();
builder.Services.AddScoped<ICoachSpecialtyService, CoachSpecialtyService>();

builder.Services.AddScoped<IUserRegistrationService, UserRegistrationService>();

builder.Services.AddScoped<IReportRepository, ReportRepository>();
builder.Services.AddScoped<IReportService, ReportService>();
builder.Services.AddScoped<IOrganizationEmailSettingsService, OrganizationEmailSettingsService>();
builder.Services.AddScoped<IOrganizationPaymentSettingsService, OrganizationPaymentSettingsService>();
builder.Services.AddScoped<IOrganizationFeatureSettingsService, OrganizationFeatureSettingsService>();
builder.Services.AddSingleton<IOrganizationEmailTemplateService, OrganizationEmailTemplateService>();
builder.Services.AddScoped<IOrganizationEmailNotificationService, OrganizationEmailNotificationService>();




// Local development uses the single "classlift" database and has no
// platform TenantRegistry to enumerate.
if (!builder.Environment.IsDevelopment())
{
    builder.Services.AddHostedService<TenantStatusUpdater>();
}



    //builder.Services.AddHostedService<ActivityStatusUpdater>();

    //builder.Services.AddHostedService<GroupCourseStatusUpdater>();

    //builder.Services.AddHostedService<RootCourseStatusUpdater>(); //Set Course to completed if completed number == session Count


// Add Identity
builder.Services.AddIdentity<User, IdentityRole<int>>(options =>
{
    options.Password.RequiredLength = 6;
    options.Password.RequireDigit = true;
    options.Password.RequireUppercase = false;
})
.AddEntityFrameworkStores<AppDbContext>()
.AddDefaultTokenProviders();

builder.Services.AddScoped<IUserClaimsPrincipalFactory<User>, TimeZoneClaimsPrincipalFactory>();



builder.Services.ConfigureApplicationCookie(options =>
{
    options.LoginPath = "/Account/Login";
    options.AccessDeniedPath = "/Account/AccessDenied";
    options.ExpireTimeSpan = TimeSpan.FromDays(14);
    options.SlidingExpiration = true;
});


// To get connectionstring
//try
//{
//    var connectionString = Environment.GetEnvironmentVariable("PlatformConnection")
//   ?? builder.Configuration.GetConnectionString("PlatformConnection");

//    builder.Services.AddDbContext<AppDbContext>(options =>
//            options.UseMySql(connectionString, ServerVersion.AutoDetect(connectionString),
//                mysqlOptions =>
//                {
//                    mysqlOptions.EnableRetryOnFailure(
//                        maxRetryCount: 5,
//                        maxRetryDelay: TimeSpan.FromSeconds(10),
//                        errorNumbersToAdd: null);
//                }
//            )
//    );
//}

//catch (Exception ex)
//{
//    Console.WriteLine("DB setup failed: " + ex.Message);
//    throw;
//}






//builder.Services.AddHttpContextAccessor();

//builder.Services.AddDbContext<BillingDbContext>(options =>
//    options.UseMySql(
//        builder.Configuration.GetConnectionString("PlatformConnection"),
//        ServerVersion.AutoDetect(builder.Configuration.GetConnectionString("PlatformConnection"))));


////Get DefaultConnectionString in Debug mode when TenantConnectionString is not available
//builder.Services.AddDbContext<AppDbContext>((serviceProvider, options) =>
//{
//    var httpContextAccessor =
//        serviceProvider.GetRequiredService<IHttpContextAccessor>();

//    var configuration =
//        serviceProvider.GetRequiredService<IConfiguration>();

//    var connectionString = httpContextAccessor.HttpContext?
//        .Items["TenantConnectionString"]?.ToString();

//    if (string.IsNullOrWhiteSpace(connectionString))
//    {
//        connectionString = configuration.GetConnectionString("DefaultConnection");
//    }

//    if (string.IsNullOrWhiteSpace(connectionString))
//        throw new InvalidOperationException("Tenant connection string not found.");

//    options.UseMySql(
//        connectionString,
//        ServerVersion.AutoDetect(connectionString),
//        mysqlOptions =>
//        {
//            mysqlOptions.EnableRetryOnFailure(
//                maxRetryCount: 5,
//                maxRetryDelay: TimeSpan.FromSeconds(10),
//                errorNumbersToAdd: null);
//        });
//});






var cultureInfo = new System.Globalization.CultureInfo("en-CA");
System.Globalization.CultureInfo.DefaultThreadCurrentCulture = cultureInfo;
System.Globalization.CultureInfo.DefaultThreadCurrentUICulture = cultureInfo;


//Register S3 Client
builder.Services.Configure<Core.R2.CloudflareR2Options>(
    builder.Configuration.GetSection("CloudflareR2"));
builder.Services.AddSingleton<Core.R2.R2StorageService>();
builder.Services.AddSingleton<OrganizationTerminologyService>();


var app = builder.Build();




//Add / health endpoint
//app.MapGet("/health", () => "OK");
app.MapGet("/health", () => Results.Ok("Healthy"));



// Automatically create roles and an admin user
using (var scope = app.Services.CreateScope())
{
    var services = scope.ServiceProvider;
   // await SeedRolesAndAdmin(services);
}



// Configure the HTTP request pipeline.
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    // The default HSTS value is 30 days. You may want to change this for production scenarios, see https://aka.ms/aspnetcore-hsts.
    app.UseHsts();
}

app.UseHttpsRedirection();



app.UseStaticFiles();

app.UseCors("Classlift");


app.UseRouting();

//Get Tenant ConnectionString
app.UseMiddleware<TenantResolutionMiddleware>();
// ? Enable session middleware
app.UseSession();



app.UseAuthentication();
app.UseAuthorization();

app.MapControllers();



app.UseEndpoints(endpoints =>
{
    // Map controller routes
    endpoints.MapControllerRoute(
        name: "default",
        pattern: "{controller=Home}/{action=Index}" // Default route points to Home/Index
    );
});

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}");


app.MapControllerRoute(
    name: "childRoute",
    pattern: "{controller=Child}/{action=ManageRegistrations}/{childId?}");




app.Run();
