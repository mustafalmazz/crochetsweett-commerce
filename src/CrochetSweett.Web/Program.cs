using System.Text.Encodings.Web;
using System.Text.Unicode;
using System.Threading.RateLimiting;
using CrochetSweett.Application.Activity;
using CrochetSweett.Infrastructure;
using CrochetSweett.Infrastructure.Identity;
using CrochetSweett.Infrastructure.Persistence;
using CrochetSweett.Web.Activity;
using CrochetSweett.Web.Areas.Admin.Controllers;
using CrochetSweett.Web.Content;
using CrochetSweett.Web.Email;
using CrochetSweett.Web.Localization;
using CrochetSweett.Web.ModelBinding;
using CrochetSweett.Web.Pricing;
using CrochetSweett.Web.Security;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.FileProviders;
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
    .AddControllersWithViews(options =>
    {
        options.Filters.Add(new AutoValidateAntiforgeryTokenAttribute());

        // Zorunlu alanlar açıkça [Required] (yerelleştirilmiş mesajla) ya da servis/domain'de doğrulanır.
        // Örtük "non-nullable = required" kuralı İngilizce mesaj üretip admin formlarında servis mesajlarını gölgeliyordu.
        options.SuppressImplicitRequiredAttributeForNonNullableReferenceTypes = true;
        ModelBindingMessages.Configure(options.ModelBindingMessageProvider);

        // Para tutarları: "12.50" ve "12,50" ikisi de 12,50 (tr-TR'de varsayılan binder "12.50"yi 1250 okur).
        options.ModelBinderProviders.Insert(0, new FlexibleDecimalModelBinderProvider());
    })
    .AddViewLocalization()
    // Vitrin form hata mesajları resx anahtarıdır ("Validation.Required"). Admin'deki Türkçe düz metinler
    // resx'te bulunmaz ve olduğu gibi gösterilir.
    .AddDataAnnotationsLocalization(options =>
        options.DataAnnotationLocalizerProvider = (_, factory) => factory.Create(typeof(SharedResource)));

// Türkçe karakterler (ş, ı, ğ...) HTML'e &#x...; yerine olduğu gibi yazılsın. Kodlama (XSS koruması) yine yapılır.
builder.Services.Configure<WebEncoderOptions>(options =>
    options.TextEncoderSettings = new TextEncoderSettings(UnicodeRanges.All));

builder.Services.AddHttpContextAccessor();
builder.Services.AddSingleton<IActivityActor, HttpActivityActor>();
builder.Services.AddExceptionHandler<ErrorActivityHandler>();
builder.Services.AddScoped<IMarketContext, MarketContext>();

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

// 2FA çerezleri: "şifre doğru, kod bekleniyor" (5 dk) ve "bu tarayıcıyı hatırla" (30 gün).
builder.Services.Configure<CookieAuthenticationOptions>(IdentityConstants.TwoFactorUserIdScheme, options =>
{
    options.Cookie.Name = "cs_2fa";
    options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
    options.Cookie.SameSite = SameSiteMode.Strict;
    options.ExpireTimeSpan = TimeSpan.FromMinutes(5);
});
builder.Services.Configure<CookieAuthenticationOptions>(IdentityConstants.TwoFactorRememberMeScheme, options =>
{
    options.Cookie.Name = "cs_2fa_rm";
    options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
    options.Cookie.SameSite = SameSiteMode.Strict;
});

builder.Services.AddAntiforgery(options =>
{
    options.Cookie.Name = "cs_af";
    options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
});

// Tek seferlik bildirimler (TempData: admin "kaydedildi", vitrin "sepete eklendi") için çerez.
builder.Services.Configure<CookieTempDataProviderOptions>(options =>
{
    options.Cookie.Name = "cs_tmp";
    options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
    options.Cookie.SameSite = SameSiteMode.Strict;
});

builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.OnRejected = async (context, _) =>
    {
        // Yönetim girişinde hız sınırına takılan (şifre deneyen) satıcıya görünsün; form sınırları sadece teknik günlükte kalır.
        if (context.HttpContext.Request.Path.StartsWithSegments("/admin", StringComparison.OrdinalIgnoreCase))
        {
            await context.HttpContext.RequestServices.GetRequiredService<IActivityLog>().WriteAsync(
                new ActivityEntry(ActivityCategory.Security, ActivityLevel.Warning, "Çok hızlı giriş denemesi engellendi") { QuietFor = TimeSpan.FromMinutes(5) });
        }
    };
    options.AddPolicy(AccountController.LoginRateLimitPolicy, context =>
        RateLimitPartition.GetFixedWindowLimiter(
            context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            _ => new FixedWindowRateLimiterOptions { PermitLimit = 10, Window = TimeSpan.FromMinutes(5) }));
    options.AddFormPolicies(builder.Configuration);
});

builder.Services.AddScoped<EmailComposer>();
builder.Services.AddScoped<EmailDispatcher>();

builder.Services.AddHealthChecks().AddDbContextCheck<AppDbContext>("database");

// Çerez/antiforgery/2FA şifreleme anahtarları: paylaşımlı hostingde uygulama havuzu kullanıcı profili olmadan çalışır ve
// anahtarlar bellekte kalır; her yeniden başlatmada admin oturumu, "bu tarayıcıyı hatırla" ve açık formlar geçersiz olurdu.
// Canlıda App_Data/keys altında saklanır (wwwroot dışında, dışarıdan erişilemez).
if (builder.Environment.IsProduction())
{
    var keysPath = builder.Configuration["DataProtection:KeysPath"]
        ?? Path.Combine(builder.Environment.ContentRootPath, "App_Data", "keys");
    builder.Services.AddDataProtection()
        .SetApplicationName("CrochetSweett")
        .PersistKeysToFileSystem(new DirectoryInfo(keysPath));
}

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
app.UseLongCacheForVersionedFiles();
app.UseRequestLog();
app.UseMiddleware<EmailFlushMiddleware>();

app.UseRouting();
app.UseRequestLocalization();
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();

app.MapStaticAssets();

// Geliştirme görselleri (Cloudinary yokken LocalImageService buraya yazar). MapStaticAssets çalışma anında
// eklenen dosyaları bilmez; bu klasör ayrıca sunulur. Canlıda AllowLocalFallback kapalı, bu blok çalışmaz.
if (app.Configuration.GetValue("Images:AllowLocalFallback", defaultValue: false))
{
    var uploads = Path.Combine(app.Environment.WebRootPath, "uploads-dev");
    Directory.CreateDirectory(uploads);
    app.UseStaticFiles(new StaticFileOptions
    {
        FileProvider = new PhysicalFileProvider(uploads),
        RequestPath = "/uploads-dev",
    });
}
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
