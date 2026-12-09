using System.Text.Encodings.Web;
using System.Text.Unicode;
using System.Threading.RateLimiting;
using CrochetSweett.Infrastructure;
using CrochetSweett.Infrastructure.Identity;
using CrochetSweett.Infrastructure.Persistence;
using CrochetSweett.Web.Areas.Admin.Controllers;
using CrochetSweett.Web.Localization;
using CrochetSweett.Web.Pricing;
using CrochetSweett.Web.Security;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.WebEncoders;
using Serilog;

var builder = WebApplication.CreateBuilder(args);

// --- Loglama: konsol + günlük dönen dosya (hosting'de log okuyabilmek için). Ayarlar appsettings'te.
builder.Services.AddSerilog((services, logger) => logger
    .ReadFrom.Configuration(builder.Configuration)
    .ReadFrom.Services(services)
    .Enrich.FromLogContext());

// --- Katmanlar
builder.Services.AddInfrastructure(builder.Configuration);

// --- Web
builder.Services.AddSiteLocalization();
builder.Services
    .AddControllersWithViews(options => options.Filters.Add(new AutoValidateAntiforgeryTokenAttribute()))
    .AddViewLocalization()
    .AddDataAnnotationsLocalization();

// Türkçe karakterler (ş, ı, ğ...) HTML'e &#x...; yerine olduğu gibi yazılsın. Kodlama (XSS koruması) yine yapılır.
builder.Services.Configure<WebEncoderOptions>(options =>
    options.TextEncoderSettings = new TextEncoderSettings(UnicodeRanges.All));

builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<ICurrencyContext, CurrencyContext>();

builder.Services.ConfigureApplicationCookie(options =>
{
    options.Cookie.Name = "cs_admin";
    options.Cookie.HttpOnly = true;
    options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
    options.Cookie.SameSite = SameSiteMode.Strict;
    options.LoginPath = "/admin/account/login";
    options.AccessDeniedPath = "/admin/account/login";
    options.ExpireTimeSpan = TimeSpan.FromHours(8);
    options.SlidingExpiration = true;
});

builder.Services.AddAntiforgery(options =>
{
    options.Cookie.Name = "cs_af";
    options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
});

builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddPolicy(AccountController.LoginRateLimitPolicy, context =>
        RateLimitPartition.GetFixedWindowLimiter(
            context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            _ => new FixedWindowRateLimiterOptions { PermitLimit = 10, Window = TimeSpan.FromMinutes(5) }));
});

builder.Services.AddHealthChecks().AddDbContextCheck<AppDbContext>("database");

var app = builder.Build();

// --- Veritabanı: migration + ilk admin. Hosting tek örnek çalıştığı için başlangıçta uygulamak güvenli.
if (app.Configuration.GetValue("Database:MigrateOnStartup", defaultValue: false))
{
    await using var scope = app.Services.CreateAsyncScope();
    await scope.ServiceProvider.GetRequiredService<AppDbContext>().Database.MigrateAsync();
    await scope.ServiceProvider.GetRequiredService<AdminSeeder>().SeedAsync();
}

// --- Pipeline
if (app.Environment.IsDevelopment())
{
    app.UseDeveloperExceptionPage();
}
else
{
    app.UseExceptionHandler("/error/500");
    app.UseHsts();
}

app.UseStatusCodePagesWithReExecute("/error/{0}");
app.UseMiddleware<SecurityHeadersMiddleware>();
app.UseHttpsRedirection();
app.UseSerilogRequestLogging();

app.UseRouting();
app.UseRequestLocalization();
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();

app.MapStaticAssets();
app.MapHealthChecks("/health");

// Kök adres: tarayıcı diline göre /en veya /tr.
app.MapGet("/", (HttpRequest request) => Results.Redirect($"/{LocalizationSetup.PickCulture(request)}"));

app.MapControllerRoute(
    name: "admin",
    pattern: "admin/{controller=Dashboard}/{action=Index}/{id?}",
    defaults: new { area = "Admin" },
    constraints: new { area = "Admin" });

app.MapControllerRoute(
    name: "default",
    pattern: $"{{{SiteCultures.RouteKey}:{SiteCultures.RouteConstraint}}}/{{controller=Home}}/{{action=Index}}/{{id?}}")
    .WithStaticAssets();

await app.RunAsync();

/// <summary>Entegrasyon testlerinde WebApplicationFactory için.</summary>
public partial class Program;
