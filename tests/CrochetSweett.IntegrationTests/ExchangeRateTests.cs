using CrochetSweett.Application.Activity;
using CrochetSweett.Application.Pricing;
using CrochetSweett.Application.Shopping;
using CrochetSweett.Domain.Common;
using CrochetSweett.Domain.Ordering;
using CrochetSweett.Infrastructure.Persistence;
using CrochetSweett.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static CrochetSweett.IntegrationTests.Infrastructure.ActivityProbe;
using static CrochetSweett.IntegrationTests.Infrastructure.PricingSeed;

namespace CrochetSweett.IntegrationTests;

/// <summary>
/// Kur yenileme (bakım işi): saat elle ilerletilir, kaynak sahtedir. Her test kendi başlangıç durumunu kurar
/// (<see cref="ResetAsync"/>): kur 40/0,9, son kontrol 6 saatten eski, kaynak sağlam.
/// </summary>
public sealed class ExchangeRateTests(ClockSiteFactory factory) : IClassFixture<ClockSiteFactory>
{
    private static readonly ExchangeRates Fifty = new(50m, 1.0m, new DateTimeOffset(2026, 12, 16, 10, 0, 0, TimeSpan.FromHours(3)));

    [Fact]
    public async Task Changed_rate_reprices_everything_and_writes_one_summary_record_and_no_per_product_record()
    {
        await ResetAsync();
        var productId = await DraftAsync(factory);
        await SetUsdAsync(factory, productId, 60m, 80m);
        await AddOptionAsync(factory, productId, 2.5m);
        await SaveShippingAsync(12.5m, 100m);

        var before = await ViewAsync(factory, productId);
        Assert.Equal(2400m, Amount(before, Currency.TRY));
        Assert.Equal(54m, Amount(before, Currency.EUR));
        Assert.Equal(100m, Adjustment(before, Currency.TRY));
        var lastId = await LastIdAsync(factory);

        factory.Rates.Rates = Fifty;
        Advance(TimeSpan.FromHours(7));
        await RunJobAsync(factory);

        // 1 $ = 50 ₺ = 1 €: ürün 3.000 ₺ / 60 €, eski fiyat 4.000 ₺ / 80 €, seçenek farkı 125 ₺ / 3 €.
        var after = await ViewAsync(factory, productId);
        Assert.Equal(60m, Amount(after, Currency.USD));
        Assert.Equal(3000m, Amount(after, Currency.TRY));
        Assert.Equal(60m, Amount(after, Currency.EUR));
        Assert.Equal(4000m, after.Prices.Single(p => p.Currency == Currency.TRY).CompareAtAmount);
        Assert.Equal(80m, after.Prices.Single(p => p.Currency == Currency.EUR).CompareAtAmount);
        Assert.Equal(130m, Adjustment(after, Currency.TRY)); // 2,5 × 50 = 125 → 130
        Assert.Equal(3m, Adjustment(after, Currency.EUR)); // 2,5 → 3

        var zone = await ZoneAsync();
        Assert.Equal((630m, 5000m), (zone.Rates.Single(r => r.Currency == Currency.TRY).Amount, zone.Rates.Single(r => r.Currency == Currency.TRY).FreeAbove));
        Assert.Equal((13m, 100m), (zone.Rates.Single(r => r.Currency == Currency.EUR).Amount, zone.Rates.Single(r => r.Currency == Currency.EUR).FreeAbove));

        // Tek özet kaydı; ürün/kargo başına fiyat kaydı yok.
        var records = await AfterAsync(factory, lastId);
        var summary = Assert.Single(records);
        Assert.Equal(ActivityCategory.Catalog, summary.Category);
        Assert.Equal(ActivityLevel.Info, summary.Level);
        Assert.Contains("Döviz kuru güncellendi", summary.Summary, StringComparison.Ordinal);
        Assert.Contains(summary.Changes, c => c.New == "50 TL");
        Assert.DoesNotContain(records, c => c.Changes.Any(x => x.Field.Contains("Fiyat (", StringComparison.Ordinal) || x.Field.Contains("Ücret (", StringComparison.Ordinal)));
    }

    [Fact]
    public async Task Source_is_not_asked_again_before_six_hours_have_passed()
    {
        await ResetAsync();
        var calls = factory.Rates.Calls;
        factory.Rates.Rates = new ExchangeRates(44m, 0.9m, Fifty.At);

        Advance(new TimeSpan(5, 59, 0));
        await RunJobAsync(factory);

        Assert.Equal(calls, factory.Rates.Calls);
        Assert.Equal(40m, (await CurrentAsync()).UsdTry);

        Advance(TimeSpan.FromMinutes(2));
        await RunJobAsync(factory);

        Assert.Equal(calls + 1, factory.Rates.Calls);
        Assert.Equal(44m, (await CurrentAsync()).UsdTry);
    }

    [Fact]
    public async Task Source_failure_keeps_the_last_rate_and_prices_and_writes_a_warning()
    {
        await ResetAsync();
        var productId = await DraftAsync(factory);
        await SetUsdAsync(factory, productId, 60m);
        var lastId = await LastIdAsync(factory);

        factory.Rates.Fail = true;
        factory.Rates.Rates = Fifty; // kaynak sağlam olsaydı fiyatlar değişirdi
        Advance(TimeSpan.FromHours(7));
        await RunJobAsync(factory); // iş yine de 200 döner

        Assert.Equal(40m, (await CurrentAsync()).UsdTry);
        var view = await ViewAsync(factory, productId);
        Assert.Equal(2400m, Amount(view, Currency.TRY));
        Assert.Equal(54m, Amount(view, Currency.EUR));

        var warning = Assert.Single(await AfterAsync(factory, lastId));
        Assert.Equal(ActivityLevel.Warning, warning.Level);
        Assert.Equal(ActivityCategory.System, warning.Category);
        Assert.Contains("kur", warning.Summary, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Jump_of_more_than_thirty_percent_is_rejected_and_the_old_rate_stays()
    {
        await ResetAsync();
        var productId = await DraftAsync(factory);
        await SetUsdAsync(factory, productId, 60m);
        var lastId = await LastIdAsync(factory);

        factory.Rates.Rates = new ExchangeRates(60m, 0.9m, Fifty.At); // +50 %
        Advance(TimeSpan.FromHours(7));
        await RunJobAsync(factory);

        Assert.Equal(40m, (await CurrentAsync()).UsdTry);
        Assert.Equal(2400m, Amount(await ViewAsync(factory, productId), Currency.TRY));
        var warning = Assert.Single(await AfterAsync(factory, lastId));
        Assert.Equal(ActivityLevel.Warning, warning.Level);

        // Sınırın içindeki değişim (+30 %) kabul edilir.
        factory.Rates.Rates = new ExchangeRates(52m, 0.9m, Fifty.At);
        Advance(TimeSpan.FromHours(7));
        await RunJobAsync(factory);
        Assert.Equal(52m, (await CurrentAsync()).UsdTry);
        Assert.Equal(3120m, Amount(await ViewAsync(factory, productId), Currency.TRY));
    }

    [Fact]
    public async Task Rate_change_does_not_touch_the_amounts_of_orders_already_placed()
    {
        await ResetAsync();
        var productId = await DraftAsync(factory);
        await SetUsdAsync(factory, productId, 60m);
        var placed = await OrderSeed.PlaceAsync(factory, factory.Clock.Now, OrderStatus.Paid, Currency.TRY, new OrderSeed.LineSpec(productId, "Çanta", 2, 2400m));

        factory.Rates.Rates = Fifty;
        Advance(TimeSpan.FromHours(7));
        await RunJobAsync(factory);

        Assert.Equal(3000m, Amount(await ViewAsync(factory, productId), Currency.TRY)); // katalog yenilendi
        await using var scope = factory.Services.CreateAsyncScope();
        var order = await scope.ServiceProvider.GetRequiredService<AppDbContext>().Orders.AsNoTracking().Include(o => o.Lines).SingleAsync(o => o.Id == placed.OrderId);
        Assert.Equal(4800m, order.Subtotal);
        Assert.Equal(4800m, order.Total);
        Assert.Equal(2400m, order.Lines.Single().UnitPrice);
    }

    // ---- Yardımcılar

    private void Advance(TimeSpan by) => factory.Clock.Now += by;

    /// <summary>Kaynak sağlam ve 40/0,9; kayıtlı kur da 40/0,9; son kontrol 6 saatten eski (önceki testlerin izi kalmaz).</summary>
    private async Task ResetAsync()
    {
        factory.Rates.Fail = false;
        factory.Rates.Rates = FakeExchangeRateSource.Default;
        Advance(TimeSpan.FromDays(2)); // aynı konuya günde bir uyarı kuralı (QuietFor) de sıfırlansın
        await RunJobAsync(factory);
        var current = await CurrentAsync();
        Assert.Equal((40m, 0.9m), (current.UsdTry, current.UsdEur));
    }

    private async Task<ExchangeRates> CurrentAsync()
    {
        await using var scope = factory.Services.CreateAsyncScope();
        return (await scope.ServiceProvider.GetRequiredService<IExchangeRateService>().CurrentAsync())!;
    }

    private async Task SaveShippingAsync(decimal usd, decimal freeAbove)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var shipping = scope.ServiceProvider.GetRequiredService<IShippingAdminService>();
        Assert.True((await shipping.SaveRateAsync(4, usd)).Succeeded);
        Assert.True((await shipping.SaveFreeLimitsAsync(new Dictionary<int, decimal?> { [4] = freeAbove })).Succeeded);
    }

    private async Task<ShippingZoneAdminView> ZoneAsync()
    {
        await using var scope = factory.Services.CreateAsyncScope();
        return (await scope.ServiceProvider.GetRequiredService<IShippingAdminService>().ListAsync()).Single(z => z.Id == 4);
    }
}

/// <summary>Hiç kur yokken ve kaynak hata verirken: dolar fiyatı kaydolur, TL/euro yoktur (yayın eksiği), kur gelince tamamlanır.</summary>
public sealed class NoExchangeRateTests : IClassFixture<SiteFactory>
{
    private readonly SiteFactory _factory;

    public NoExchangeRateTests(SiteFactory factory)
    {
        _factory = factory;
        _factory.Rates.Fail = true;
    }

    [Fact]
    public async Task Dollar_price_is_saved_without_try_and_eur_and_shows_up_as_a_publish_gap_until_the_rate_arrives()
    {
        var productId = await PricingSeed.DraftAsync(_factory);

        await PricingSeed.SetUsdAsync(_factory, productId, 60m);

        var view = await PricingSeed.ViewAsync(_factory, productId);
        Assert.Equal(60m, PricingSeed.Amount(view, Currency.USD));
        Assert.Null(PricingSeed.Amount(view, Currency.TRY));
        Assert.Null(PricingSeed.Amount(view, Currency.EUR));
        Assert.Contains(view.PublishProblems, p => p.Contains("fiyat", StringComparison.OrdinalIgnoreCase));

        // Kur alınamıyorken bakım işi de patlamaz; fiyatlar yine eksik kalır.
        await PricingSeed.RunJobAsync(_factory);
        Assert.Null(PricingSeed.Amount(await PricingSeed.ViewAsync(_factory, productId), Currency.TRY));

        // Kaynak düzelince ilk bakım işinde TL ve euro hesaplanır.
        _factory.Rates.Fail = false;
        await PricingSeed.RunJobAsync(_factory);
        var after = await PricingSeed.ViewAsync(_factory, productId);
        Assert.Equal(2400m, PricingSeed.Amount(after, Currency.TRY));
        Assert.Equal(54m, PricingSeed.Amount(after, Currency.EUR));
    }
}

/// <summary>İlk kur alımı fiyat kaydı sırasında olur (kur henüz yok); ürünün kendi işlem kaydı yine yazılmalı.</summary>
public sealed class FirstRateFetchTests : IClassFixture<SiteFactory>
{
    private readonly SiteFactory _factory;

    public FirstRateFetchTests(SiteFactory factory) => _factory = factory;

    [Fact]
    public async Task First_ever_price_save_still_writes_the_product_activity_record()
    {
        var productId = await PricingSeed.DraftAsync(_factory);
        var name = (await PricingSeed.ViewAsync(_factory, productId)).Details.NameTr;
        var lastId = await LastIdAsync(_factory);

        await PricingSeed.SetUsdAsync(_factory, productId, 60m); // kur ilk kez bu istekte alınır

        var records = await AfterAsync(_factory, lastId);
        var product = Assert.Single(records, r => string.Equals(r.Subject, name, StringComparison.Ordinal));
        Assert.Contains(product.Changes, c => c.Field == "Fiyat (USD)" && c.New == "60,00");
    }
}
