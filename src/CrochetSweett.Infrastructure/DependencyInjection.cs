using CrochetSweett.Application.Activity;
using CrochetSweett.Application.Catalog;
using CrochetSweett.Application.Content;
using CrochetSweett.Application.Engagement;
using CrochetSweett.Application.Images;
using CrochetSweett.Application.Maintenance;
using CrochetSweett.Application.Notifications;
using CrochetSweett.Application.Ordering;
using CrochetSweett.Application.Payments;
using CrochetSweett.Application.Pricing;
using CrochetSweett.Application.Shopping;
using CrochetSweett.Infrastructure.Activity;
using CrochetSweett.Infrastructure.Catalog;
using CrochetSweett.Infrastructure.Shopping;
using CrochetSweett.Infrastructure.Identity;
using CrochetSweett.Infrastructure.Content;
using CrochetSweett.Infrastructure.Engagement;
using CrochetSweett.Infrastructure.Images;
using CrochetSweett.Infrastructure.Email;
using CrochetSweett.Infrastructure.Maintenance;
using CrochetSweett.Infrastructure.Ordering;
using CrochetSweett.Infrastructure.Payments;
using CrochetSweett.Infrastructure.Persistence;
using CrochetSweett.Infrastructure.Pricing;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace CrochetSweett.Infrastructure;

public static class DependencyInjection
{
    public const string ConnectionStringName = "Default";

    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);

        var connectionString = configuration.GetConnectionString(ConnectionStringName)
            ?? throw new InvalidOperationException($"ConnectionStrings:{ConnectionStringName} ayarlanmamış.");

        services.AddSingleton<AuditInterceptor>();
        services.TryAddSingleton<IActivityActor, SystemActivityActor>();
        services.AddSingleton<ActivityInterceptor>();
        services.AddSingleton<IActivityLog, ActivityLog>();
        services.AddDbContext<AppDbContext>((sp, options) => options
            .UseSqlServer(connectionString, sql => sql.EnableRetryOnFailure(maxRetryCount: 3))
            .AddInterceptors(sp.GetRequiredService<AuditInterceptor>(), sp.GetRequiredService<ActivityInterceptor>()));

        services
            .AddIdentity<IdentityUser, IdentityRole>(options =>
            {
                options.User.RequireUniqueEmail = true;
                options.SignIn.RequireConfirmedAccount = false;

                options.Password.RequiredLength = 12;
                options.Password.RequireNonAlphanumeric = false;

                options.Lockout.AllowedForNewUsers = true;
                options.Lockout.MaxFailedAccessAttempts = 5;
                options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
            })
            .AddEntityFrameworkStores<AppDbContext>()
            .AddDefaultTokenProviders();

        services.Configure<AdminOptions>(configuration.GetSection(AdminOptions.SectionName));
        services.AddScoped<AdminSeeder>();

        services.AddSingleton(TimeProvider.System);

        // Görseller: Cloudinary ayarlıysa o, değilse (sadece izin verilen ortamlarda) yerel klasör.
        var imageSection = configuration.GetSection(ImageOptions.SectionName);
        services.Configure<ImageOptions>(imageSection);
        var imageOptions = imageSection.Get<ImageOptions>() ?? new ImageOptions();
        if (imageOptions.CloudinaryConfigured)
        {
            services.AddSingleton<IImageService, CloudinaryImageService>();
        }
        else if (imageOptions.AllowLocalFallback)
        {
            services.AddSingleton<IImageService, LocalImageService>();
        }
        else
        {
            // Başlangıçta değil kullanımda hata ver: EF araçları ve sağlık kontrolü görsel ayarı olmadan da çalışabilsin.
            services.AddSingleton<IImageService>(_ =>
                throw new InvalidOperationException("Images:CloudName/ApiKey/ApiSecret ayarlanmamış (Cloudinary)."));
        }

        // Katalog
        services.AddScoped<ICategoryAdminService, CategoryAdminService>();
        services.AddScoped<ICategoryCatalog, CategoryCatalog>();
        services.AddScoped<IProductAdminService, ProductAdminService>();
        services.AddScoped<IProductCatalog, ProductCatalog>();
        services.AddScoped<CartService>();
        services.AddScoped<ICartService>(sp => sp.GetRequiredService<CartService>());
        services.AddScoped<ShippingCalculator>();
        services.AddScoped<IShippingCalculator>(sp => sp.GetRequiredService<ShippingCalculator>());
        services.AddScoped<IMarketResolver>(sp => sp.GetRequiredService<ShippingCalculator>());
        services.AddScoped<ICheckoutService, CheckoutService>();
        services.AddScoped<IOrderTracking, OrderTracking>();
        services.AddScoped<IShippingAdminService, ShippingAdminService>();
        services.AddScoped<IShippingZoneCountryService, ShippingZoneCountryService>();
        services.AddScoped<IOrderAdminService, OrderAdminService>();
        services.AddScoped<ILegalContentService, LegalContentService>();

        // Site içeriği ve müşteri etkileşimi (iletişim, özel sipariş, yorumlar)
        services.AddMemoryCache();
        services.AddScoped<ISiteContentService, SiteContentService>();
        services.AddScoped<IHomeSlideService, HomeSlideService>();
        services.AddScoped<CustomerPhotoUploader>();
        services.AddScoped<IContactService, ContactService>();
        services.AddScoped<ICustomRequestService, CustomRequestService>();
        services.AddScoped<IReviewService, ReviewService>();
        services.AddScoped<IEngagementAdminService, EngagementAdminService>();
        services.AddScoped<ICustomQuoteService, CustomQuoteService>();

        // E-posta: giden kutusu (iş kaydıyla aynı işlemde) + SMTP. Ayar yoksa e-postalar kuyrukta bekler.
        services.AddDataProtection();
        services.AddSingleton<AccessKeyProtector>();
        services.Configure<EmailOptions>(configuration.GetSection(EmailOptions.SectionName));
        services.AddScoped<IEmailOutbox, EmailOutbox>();
        services.AddScoped<IEmailSender, SmtpEmailSender>();
        services.AddScoped<INotificationData, NotificationData>();

        // Ödeme: iyzico (anahtarlar user-secrets / ortam değişkeni). Ayarlı değilse ödeme başlatılamaz, sipariş "ödeme bekleniyor"da kalır.
        var iyzicoSection = configuration.GetSection(IyzicoOptions.SectionName);
        services.Configure<IyzicoOptions>(iyzicoSection);
        var iyzicoBaseUrl = iyzicoSection.Get<IyzicoOptions>()?.BaseUrl ?? IyzicoOptions.SandboxBaseUrl;
        services.AddHttpClient<IPaymentGateway, IyzicoGateway>(client =>
        {
            client.BaseAddress = new Uri(iyzicoBaseUrl);
            client.Timeout = TimeSpan.FromSeconds(30);
        });
        services.AddScoped<IPaymentService, PaymentService>();
        // Fiyatlar dolar girilir; TL/euro TCMB kuruyla hesaplanır.
        services.AddHttpClient<IExchangeRateSource, TcmbRateSource>(client => client.Timeout = TimeSpan.FromSeconds(30));
        services.AddScoped<IExchangeRateService, ExchangeRateService>();
        services.AddScoped<IMaintenanceService, MaintenanceService>();
        services.AddScoped<ISiteReadiness, SiteReadiness>();

        return services;
    }
}
