using CrochetSweett.Application.Pricing;
using CrochetSweett.Domain.Common;

namespace CrochetSweett.IntegrationTests.Infrastructure;

/// <summary>Testlerde TCMB'ye gidilmez: sabit kur (1 $ = 40 ₺ = 0,9 €). Bir test kuru değiştirebilir ya da hata verdirebilir.</summary>
public sealed class FakeExchangeRateSource : IExchangeRateSource
{
    public static readonly ExchangeRates Default = new(40m, 0.9m, new DateTimeOffset(2026, 12, 15, 15, 30, 0, TimeSpan.FromHours(3)));

    public ExchangeRates Rates { get; set; } = Default;

    public bool Fail { get; set; }

    public int Calls { get; private set; }

    public Task<ExchangeRates> FetchAsync(CancellationToken cancellationToken = default)
    {
        Calls++;
        return Fail ? throw new HttpRequestException("TCMB'ye ulaşılamadı (test)") : Task.FromResult(Rates);
    }
}
