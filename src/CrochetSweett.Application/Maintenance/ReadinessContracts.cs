using CrochetSweett.Domain.Content;

namespace CrochetSweett.Application.Maintenance;

/// <summary>Admin panelindeki "Yayına hazırlık" listesi için veri ve ayar durumu.</summary>
public interface ISiteReadiness
{
    Task<ReadinessReport> CheckAsync(CancellationToken cancellationToken = default);
}

/// <param name="PaymentsConfigured">iyzico anahtarları girilmiş.</param>
/// <param name="PaymentsLive">iyzico canlı adrese bağlı (sandbox değil).</param>
/// <param name="ImagesInCloud">Görseller Cloudinary'de (yerel klasör değil).</param>
/// <param name="MissingLegal">Türkçe ya da İngilizce metni boş yasal metinler.</param>
/// <param name="UneditedShippingZones">Yer tutucu ücretleri hiç kaydedilmemiş kargo bölgeleri.</param>
/// <param name="PublishedProducts">Yayındaki ürün sayısı.</param>
public sealed record ReadinessReport(
    bool PaymentsConfigured,
    bool PaymentsLive,
    bool ImagesInCloud,
    IReadOnlyList<LegalDocumentKind> MissingLegal,
    IReadOnlyList<string> UneditedShippingZones,
    int PublishedProducts);
