using CrochetSweett.Web.Activity;
using Microsoft.AspNetCore.Http;
using Serilog.Events;

namespace CrochetSweett.UnitTests.Web;

public sealed class RequestLoggingTests
{
    [Theory]
    [InlineData("/en/products", 500, 20, false, LogEventLevel.Error)]
    [InlineData("/en/products", 503, 20, false, LogEventLevel.Error)]
    [InlineData("/en/products", 200, 20, true, LogEventLevel.Error)] // işlenmeyen istisna
    [InlineData("/health", 500, 20, false, LogEventLevel.Error)] // sessiz yollar da hata verirse görünür
    [InlineData("/en/products", 429, 20, false, LogEventLevel.Warning)]
    [InlineData("/en/products", 200, 3000, false, LogEventLevel.Warning)]
    [InlineData("/en/products", 200, 2999, false, LogEventLevel.Information)]
    [InlineData("/health", 200, 5000, false, LogEventLevel.Warning)] // yavaş sağlık kontrolü de dikkat çeker
    [InlineData("/health", 200, 5, false, LogEventLevel.Debug)]
    [InlineData("/health/ready", 200, 5, false, LogEventLevel.Debug)]
    [InlineData("/healthy-snacks", 200, 5, false, LogEventLevel.Information)]
    [InlineData("/css/site.css", 200, 5, false, LogEventLevel.Debug)]
    [InlineData("/img/a.webp", 304, 5, false, LogEventLevel.Debug)]
    [InlineData("/en/products", 200, 20, false, LogEventLevel.Information)]
    [InlineData("/en/products", 404, 20, false, LogEventLevel.Information)]
    [InlineData("/admin/Activity", 302, 20, false, LogEventLevel.Information)]
    public void Level_depends_on_failure_slowness_and_whether_the_path_is_noise(string path, int status, double elapsed, bool failed, LogEventLevel expected)
    {
        var level = RequestLogging.LevelOf(new PathString(path), status, elapsed, failed);

        Assert.Equal(expected, level);
    }
}
