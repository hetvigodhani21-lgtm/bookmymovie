using System.Globalization;
using System.Net.Http.Headers;
using System.Text;
using System.Threading.RateLimiting;
using BookMyMovie.Web.Data;
using BookMyMovie.Web.Models;
using BookMyMovie.Web.Options;
using BookMyMovie.Web.Services;
using BookMyMovie.Web.Services.Email;
using BookMyMovie.Web.Services.Payments;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Localization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Options;

var builder = WebApplication.CreateBuilder(args);
var configuration = builder.Configuration;

// Options
builder.Services.Configure<AppOptions>(configuration.GetSection(AppOptions.Section));
builder.Services.Configure<BookingOptions>(configuration.GetSection(BookingOptions.Section));
builder.Services.Configure<JobOptions>(configuration.GetSection(JobOptions.Section));
builder.Services.Configure<PaymentOptions>(configuration.GetSection(PaymentOptions.Section));
builder.Services.Configure<RazorpayOptions>(configuration.GetSection(RazorpayOptions.Section));
builder.Services.Configure<EmailOptions>(configuration.GetSection(EmailOptions.Section));
builder.Services.Configure<SeedOptions>(configuration.GetSection(SeedOptions.Section));
builder.Services.AddOptions<TicketOptions>()
    .Bind(configuration.GetSection(TicketOptions.Section))
    .Validate(o => !string.IsNullOrWhiteSpace(o.SigningKey), "Tickets:SigningKey must be configured (it signs e-ticket QR codes).")
    .ValidateOnStart();

// Data
var connectionString = configuration.GetConnectionString("Default")
    ?? throw new InvalidOperationException("Connection string 'Default' is not configured.");
var serverVersion = ServerVersion.Parse(configuration["Database:ServerVersion"] ?? "10.4.32-mariadb");
builder.Services.AddDbContext<AppDbContext>(options => options.UseMySql(connectionString, serverVersion));

// Identity
builder.Services
    .AddIdentity<ApplicationUser, IdentityRole>(options =>
    {
        options.Stores.SchemaVersion = IdentitySchemaVersions.Version2;
        options.User.RequireUniqueEmail = true;
        options.SignIn.RequireConfirmedAccount = false;
        options.Lockout.MaxFailedAccessAttempts = 5;
        options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(5);
    })
    .AddEntityFrameworkStores<AppDbContext>()
    .AddDefaultTokenProviders()
    .AddClaimsPrincipalFactory<AppClaimsPrincipalFactory>();

builder.Services.ConfigureApplicationCookie(options =>
{
    options.LoginPath = "/account/login";
    options.LogoutPath = "/account/logout";
    options.AccessDeniedPath = "/account/access-denied";
    options.ExpireTimeSpan = TimeSpan.FromDays(7);
    options.SlidingExpiration = true;
});

// Application services
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<IAppClock, AppClock>();
builder.Services.AddMemoryCache();
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<DbSeeder>();
builder.Services.AddScoped<CityContext>();
builder.Services.AddScoped<CatalogService>();
builder.Services.AddScoped<SeatReservationService>();
builder.Services.AddScoped<CouponService>();
builder.Services.AddScoped<CheckoutService>();
builder.Services.AddScoped<BookingService>();
builder.Services.AddScoped<PaymentProcessor>();
builder.Services.AddScoped<RefundService>();
builder.Services.AddScoped<BookingNotifier>();
builder.Services.AddSingleton<TicketService>();
builder.Services.AddSingleton<MovieImageStorage>();
builder.Services.AddSingleton<EmailQueue>();
builder.Services.AddHostedService<EmailSenderService>();
builder.Services.AddHostedService<BookingMaintenanceService>();

// Payments: Razorpay, or the in-memory fake gateway for local development only.
var useFakeGateway = builder.Environment.IsDevelopment()
    && string.Equals(configuration["Payments:Provider"], PaymentOptions.Fake, StringComparison.OrdinalIgnoreCase);
if (useFakeGateway)
{
    builder.Services.AddSingleton<FakePaymentGateway>();
    builder.Services.AddSingleton<IPaymentGateway>(services => services.GetRequiredService<FakePaymentGateway>());
}
else
{
    builder.Services.AddHttpClient<RazorpayClient>((services, http) =>
    {
        var razorpay = services.GetRequiredService<IOptions<RazorpayOptions>>().Value;
        http.BaseAddress = new Uri("https://api.razorpay.com/v1/");
        http.Timeout = TimeSpan.FromSeconds(30);
        var credentials = Convert.ToBase64String(Encoding.ASCII.GetBytes($"{razorpay.KeyId}:{razorpay.KeySecret}"));
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Basic", credentials);
    });
    builder.Services.AddScoped<IPaymentGateway, RazorpayGateway>();
}

// Rate limits on the endpoints worth abusing: login/registration and seat holds/payment orders.
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddPolicy(RateLimitPolicies.Login, context => RateLimitPartition.GetFixedWindowLimiter(
        context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 20, Window = TimeSpan.FromMinutes(1) }));
    options.AddPolicy(RateLimitPolicies.Booking, context => RateLimitPartition.GetFixedWindowLimiter(
        context.User.Identity?.Name ?? context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 30, Window = TimeSpan.FromMinutes(1) }));
});

builder.Services.AddControllersWithViews(options => options.Filters.Add(new AutoValidateAntiforgeryTokenAttribute()));

var india = CultureInfo.GetCultureInfo("en-IN");
CultureInfo.DefaultThreadCurrentCulture = india;
CultureInfo.DefaultThreadCurrentUICulture = india;

var app = builder.Build();

await using (var scope = app.Services.CreateAsyncScope())
{
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    await db.Database.MigrateAsync();
    await scope.ServiceProvider.GetRequiredService<DbSeeder>().SeedAsync();
}

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/error");
    app.UseHsts();
}

app.UseStatusCodePagesWithReExecute("/status/{0}");
app.UseHttpsRedirection();
app.UseRequestLocalization(new RequestLocalizationOptions
{
    DefaultRequestCulture = new RequestCulture(india),
    SupportedCultures = [india],
    SupportedUICultures = [india],
});

var uploadsRoot = MovieImageStorage.UploadsRoot(app.Environment);
Directory.CreateDirectory(uploadsRoot);
app.UseStaticFiles(new StaticFileOptions
{
    FileProvider = new PhysicalFileProvider(uploadsRoot),
    RequestPath = "/uploads",
});

app.UseRouting();
app.UseAuthentication();
app.UseRateLimiter(); // after authentication, so booking limits are partitioned per signed-in user
app.UseAuthorization();

app.MapStaticAssets();

app.MapControllerRoute(
    name: "areas",
    pattern: "{area:exists}/{controller=Dashboard}/{action=Index}/{id?}")
    .WithStaticAssets();

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}")
    .WithStaticAssets();

app.Run();
