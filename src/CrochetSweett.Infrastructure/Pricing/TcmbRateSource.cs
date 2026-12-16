using System.Globalization;
using System.Xml.Linq;
using CrochetSweett.Application.Pricing;
using CrochetSweett.Domain.Common;

namespace CrochetSweett.Infrastructure.Pricing;

/// <summary>
/// TCMB'nin günlük kur dosyası (https://www.tcmb.gov.tr/kurlar/today.xml). Döviz satış kuru kullanılır;
/// dolar/euro paritesi iki TL kurundan hesaplanır. Kur iş günlerinde 15:30 civarında yayımlanır.
/// </summary>
internal sealed class TcmbRateSource(HttpClient http, TimeProvider time) : IExchangeRateSource
{
    public static readonly Uri Address = new("https://www.tcmb.gov.tr/kurlar/today.xml");

    public async Task<ExchangeRates> FetchAsync(CancellationToken cancellationToken = default)
    {
        await using var stream = await http.GetStreamAsync(Address, cancellationToken);
        var document = await XDocument.LoadAsync(stream, LoadOptions.None, cancellationToken);
        return Parse(document, time.GetUtcNow());
    }

    internal static ExchangeRates Parse(XDocument document, DateTimeOffset fallbackAt)
    {
        ArgumentNullException.ThrowIfNull(document);
        var usdTry = Selling(document, "USD");
        var eurTry = Selling(document, "EUR");
        var at = DateTime.TryParseExact(
            (string?)document.Root?.Attribute("Date"),
            "MM/dd/yyyy",
            CultureInfo.InvariantCulture,
            DateTimeStyles.None,
            out var date)
            ? new DateTimeOffset(date.Date.AddHours(15).AddMinutes(30), TimeSpan.FromHours(3))
            : fallbackAt;
        return new ExchangeRates(usdTry, Math.Round(usdTry / eurTry, 6), at);
    }

    private static decimal Selling(XDocument document, string code)
    {
        var text = document.Descendants("Currency")
            .FirstOrDefault(c => string.Equals((string?)c.Attribute("CurrencyCode"), code, StringComparison.Ordinal))
            ?.Element("ForexSelling")?.Value;
        return decimal.TryParse(text, NumberStyles.Number, CultureInfo.InvariantCulture, out var value) && value > 0
            ? value
            : throw new FormatException($"TCMB dosyasında {code} satış kuru yok.");
    }
}
