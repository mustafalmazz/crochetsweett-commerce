using CrochetSweett.Domain.Common;

namespace CrochetSweett.Application.Pricing;

/// <summary>
/// Satıcı fiyatları dolar girer; TL ve euro fiyatları TCMB kuruyla hesaplanıp saklanır (bkz. <see cref="UsdPricing"/>).
/// Kur bakım işinde günde birkaç kez kontrol edilir; değiştiyse bütün ürün ve kargo fiyatları yeniden hesaplanır.
/// Kur alınamazsa son kur kullanılmaya devam eder. Verilmiş siparişlerin tutarı değişmez.
/// </summary>
public interface IExchangeRateService
{
    /// <summary>Kayıtlı son kur; hiç alınmadıysa null.</summary>
    Task<ExchangeRates?> CurrentAsync(CancellationToken cancellationToken = default);

    /// <summary>Kayıtlı kur; hiç yoksa hemen almayı dener (ilk fiyat girişinde beklemesin). Alınamazsa null.</summary>
    Task<ExchangeRates?> EnsureAsync(CancellationToken cancellationToken = default);

    /// <summary>Son kontrol eskiyse (ya da <paramref name="force"/>) kuru yeniden alır; değiştiyse bütün TL/euro fiyatlarını yeniden hesaplar.</summary>
    Task<RateRefresh> RefreshAsync(bool force = false, CancellationToken cancellationToken = default);
}

/// <param name="Checked">Bu çalıştırmada kaynağa soruldu mu.</param>
/// <param name="Rates">Geçerli kur (alınamadıysa son kayıtlı kur; o da yoksa null).</param>
/// <param name="Repriced">Fiyatı yeniden hesaplanan ürün ve kargo bölgesi sayısı.</param>
/// <param name="Problem">Kur alınamadıysa nedeni.</param>
public sealed record RateRefresh(bool Checked, ExchangeRates? Rates, int Repriced, string? Problem);

/// <summary>Kurun alındığı yer (TCMB). Testlerde sahtesi kullanılır.</summary>
public interface IExchangeRateSource
{
    Task<ExchangeRates> FetchAsync(CancellationToken cancellationToken = default);
}
