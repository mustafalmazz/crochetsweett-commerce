using CrochetSweett.Application.Pricing;
using CrochetSweett.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace CrochetSweett.IntegrationTests.Infrastructure;

/// <summary>
/// Uygulamayı gerçek SQL Server ile ayağa kaldırır. Her test sınıfı için ayrı, geçici bir veritabanı açılır ve sonunda silinir.
/// Sunucu: CS_TEST_SQL ortam değişkeni (CI'da SQL Server konteyneri), yoksa yerel LocalDB.
/// </summary>
public class SiteFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    public const string AdminEmail = "admin@test.local";

    /// <summary>Zamanlanmış iş anahtarı; sadece testler için.</summary>
    public const string JobKey = "test-job-key-0123456789abcdef0123456789";

    // Sadece bu geçici test veritabanı için üretilen şifre; hiçbir gerçek hesaba ait değildir.
    public static readonly string AdminPassword = "Test-" + Guid.NewGuid().ToString("N");

    private readonly string _connectionString = BuildConnectionString();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("ConnectionStrings:Default", _connectionString);
        builder.UseSetting("Database:MigrateOnStartup", "true");
        builder.UseSetting("Admin:Email", AdminEmail);
        builder.UseSetting("Admin:InitialPassword", AdminPassword);
        builder.UseSetting("Images:AllowLocalFallback", "true");
        builder.UseSetting("Jobs:Key", JobKey);
        builder.UseSetting("RateLimits:FormScale", "100");
        builder.ConfigureTestServices(services => services.AddSingleton<IExchangeRateSource>(Rates));
        builder.ConfigureTestServices(ConfigureServices);
    }

    /// <summary>Sahte kur kaynağı (TCMB'ye gidilmez).</summary>
    public FakeExchangeRateSource Rates { get; } = new();

    /// <summary>Türeyen fixture'lar servisleri sahteleriyle değiştirir (ör. ödeme sağlayıcısı).</summary>
    protected virtual void ConfigureServices(IServiceCollection services)
    {
    }

    public HttpClient CreateBrowser() => CreateClient(new WebApplicationFactoryClientOptions
    {
        BaseAddress = new Uri("https://localhost"),
        AllowAutoRedirect = false,
        HandleCookies = true,
    });

    public Task InitializeAsync() => Task.CompletedTask;

    async Task IAsyncLifetime.DisposeAsync()
    {
        await using (var scope = Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<AppDbContext>().Database.EnsureDeletedAsync();
        }

        await DisposeAsync();
    }

    private static string BuildConnectionString()
    {
        var database = "CrochetSweett_Test_" + Guid.NewGuid().ToString("N");
        var server = Environment.GetEnvironmentVariable("CS_TEST_SQL");
        return string.IsNullOrWhiteSpace(server)
            ? $"Server=(localdb)\\MSSQLLocalDB;Database={database};Trusted_Connection=True;TrustServerCertificate=True"
            : $"{server.TrimEnd(';')};Database={database}";
    }
}
