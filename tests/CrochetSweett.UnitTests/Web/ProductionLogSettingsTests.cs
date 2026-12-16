using Microsoft.Extensions.Configuration;
using Serilog;

namespace CrochetSweett.UnitTests.Web;

/// <summary>
/// Canlı günlük ayarı (appsettings.Production.json) gerçekten okunabiliyor mu? Bir ayar adı yanlış yazılırsa Serilog başlangıçta
/// hata verir ve site canlıda hiç açılmaz; bunu yayından önce burada yakalarız.
/// </summary>
public sealed class ProductionLogSettingsTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "cs-logtest-" + Guid.NewGuid().ToString("N"));

    [Fact]
    public void Production_file_log_settings_load_and_write_a_line_in_the_configured_format()
    {
        var web = Path.Combine(RepositoryRoot(), "src", "CrochetSweett.Web");
        var configuration = new ConfigurationBuilder()
            .AddJsonFile(Path.Combine(web, "appsettings.json"))
            .AddJsonFile(Path.Combine(web, "appsettings.Production.json"))
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Serilog:WriteTo:0:Name"] = "File", // konsolu testte de dosyaya yönlendir: çıktı kirlenmesin
                ["Serilog:WriteTo:0:Args:path"] = Path.Combine(_folder, "console-.txt"),
                ["Serilog:WriteTo:1:Args:path"] = Path.Combine(_folder, "log-.txt"),
            })
            .Build();

        using (var logger = new LoggerConfiguration().ReadFrom.Configuration(configuration).CreateLogger())
        {
            logger.Information("Deneme satırı {Number}", 42);
        }

        var file = Assert.Single(Directory.GetFiles(_folder, "log-*.txt"));
        var line = File.ReadAllText(file);
        Assert.Matches(@"^\d{4}-\d{2}-\d{2} \d{2}:\d{2}:\d{2}\.\d{3} [+-]\d{2}:\d{2} \[INF\] ", line);
        Assert.Contains("Deneme satırı 42", line, StringComparison.Ordinal);
    }

    public void Dispose()
    {
        if (Directory.Exists(_folder))
        {
            Directory.Delete(_folder, recursive: true);
        }
    }

    private static string RepositoryRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            if (Directory.Exists(Path.Combine(dir.FullName, "src", "CrochetSweett.Web")))
            {
                return dir.FullName;
            }
        }

        throw new InvalidOperationException("Depo kökü bulunamadı.");
    }
}
