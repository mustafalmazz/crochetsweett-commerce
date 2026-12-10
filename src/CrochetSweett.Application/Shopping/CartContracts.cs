using CrochetSweett.Application.Catalog;
using CrochetSweett.Domain.Common;

namespace CrochetSweett.Application.Shopping;

/// <summary>
/// Misafir sepeti. Sepet kimliği cookie'de taşınır (Web katmanı); kimlik yoksa ya da bilinmiyorsa sepet boş sayılır.
/// Hata mesajları vitrinde iki dilde gösterileceği için servis metin değil <see cref="CartProblem"/> kodu döndürür.
/// </summary>
public interface ICartService
{
    /// <summary>Sepeti güncel fiyatlarla çizer. Artık satılmayan satırlar listede kalır ama toplama girmez.</summary>
    Task<CartView> GetAsync(Guid? cartId, string culture, Currency currency, CancellationToken cancellationToken = default);

    /// <summary>Başlıktaki sepet rozeti için toplam adet (hızlı sorgu).</summary>
    Task<int> CountAsync(Guid? cartId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Ürünü ekler. Sepet yoksa oluşturur; dönen <see cref="CartAddResult.CartId"/> cookie'ye yazılmalı.
    /// Ürün yayında değilse ya da seçim geçersizse (eksik zorunlu seçim, sunulmayan değer) eklenmez.
    /// </summary>
    Task<CartAddResult> AddAsync(Guid? cartId, int productId, IReadOnlyCollection<int> optionValueIds, int quantity, CancellationToken cancellationToken = default);

    /// <summary>0 satırı siler. Satır yoksa false.</summary>
    Task<bool> SetQuantityAsync(Guid? cartId, int itemId, int quantity, CancellationToken cancellationToken = default);

    /// <summary>Zamanlanmış iş (cron uç noktası): bu tarihten beri dokunulmamış sepetleri siler. Silinen sayısı.</summary>
    Task<int> PurgeAbandonedAsync(DateTimeOffset notUpdatedSince, CancellationToken cancellationToken = default);
}

public enum CartProblem
{
    None,

    /// <summary>Ürün yok, yayında değil ya da bu para biriminde fiyatı yok.</summary>
    ProductUnavailable,

    /// <summary>Seçimler geçersiz: zorunlu seçenek seçilmemiş ya da seçilen değer artık sunulmuyor.</summary>
    OptionsInvalid,

    /// <summary>Satır üst sınırına ulaşıldı; adet sınıra çekildi (ürün yine de sepette).</summary>
    QuantityCapped,

    /// <summary>Sepette çok fazla farklı ürün var.</summary>
    CartFull,
}

public sealed record CartAddResult(Guid? CartId, CartProblem Problem)
{
    /// <summary>Ürün sepette (adet sınıra çekilmiş olsa bile).</summary>
    public bool Added => Problem is CartProblem.None or CartProblem.QuantityCapped;
}

public sealed record CartView(
    IReadOnlyList<CartLineView> Lines,
    Money Subtotal,
    int ItemCount,
    int ProductionDaysMax,
    bool HasUnavailableLines)
{
    public bool IsEmpty => Lines.Count == 0;
}

/// <summary>
/// Sepet satırı. <see cref="IsAvailable"/> false ise (ürün yayından kalktı, seçenek artık sunulmuyor) fiyatlar null'dır
/// ve satır toplama girmez; müşteri satırı silmeli.
/// </summary>
public sealed record CartLineView(
    int ItemId,
    int ProductId,
    string Name,
    string Slug,
    IReadOnlyList<string> Options,
    ProductImageView? Image,
    int Quantity,
    Money? UnitPrice,
    Money? LineTotal,
    bool IsAvailable);
