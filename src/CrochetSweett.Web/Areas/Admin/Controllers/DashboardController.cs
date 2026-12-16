using CrochetSweett.Application.Activity;
using CrochetSweett.Application.Engagement;
using CrochetSweett.Application.Maintenance;
using CrochetSweett.Application.Ordering;
using CrochetSweett.Web.Content;
using CrochetSweett.Web.Controllers;
using CrochetSweett.Web.Seo;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;

namespace CrochetSweett.Web.Areas.Admin.Controllers;

/// <summary>Panel: sipariş sayıları ve yayından önce tamamlanması gerekenlerin listesi.</summary>
public sealed class DashboardController(
    IOrderAdminService orders,
    IEngagementAdminService engagement,
    ISiteReadiness readiness,
    IActivityLog activity,
    TimeProvider time,
    IConfiguration configuration,
    UserManager<IdentityUser> users) : AdminControllerBase
{
    /// <summary>Paneldeki uyarı son bu kadar günün sorunlarını sayar.</summary>
    public const int ErrorDays = 7;

    public async Task<IActionResult> Index(CancellationToken cancellationToken)
    {
        var counts = await orders.CountsAsync(cancellationToken);
        var sales = await orders.SalesSummaryAsync(cancellationToken);
        var pending = await engagement.CountsAsync(cancellationToken);
        var report = await readiness.CheckAsync(cancellationToken);
        var user = await users.GetUserAsync(User);
        var twoFactor = user is not null && await users.GetTwoFactorEnabledAsync(user);
        return View(new DashboardPage(counts, ReadinessChecklist.Build(report, configuration, twoFactor), pending) { Sales = sales, RecentErrors = await activity.CountErrorsSinceAsync(time.GetUtcNow().AddDays(-ErrorDays), cancellationToken) });
    }
}

public sealed record DashboardPage(OrderCounts Counts, IReadOnlyList<ReadinessItem> Readiness, EngagementCounts Pending)
{
    public int ReadyCount => Readiness.Count(i => i.Ok);

    public SalesSummary? Sales { get; init; }

    public int RecentErrors { get; init; }
}

/// <summary>Controller: düzeltmenin yapıldığı admin ekranı (yoksa hosting ayarıdır, yayın rehberine bakılır).</summary>
public sealed record ReadinessItem(string Title, bool Ok, string Detail, string? Controller = null, string? LinkText = null);

/// <summary>Panel listesi. Metinler satıcı için: teknik terim yerine ne olacağını söyler.</summary>
public static class ReadinessChecklist
{
    private const int MinimumJobKeyLength = 32;

    public static IReadOnlyList<ReadinessItem> Build(ReadinessReport report, IConfiguration configuration, bool twoFactorEnabled)
    {
        ArgumentNullException.ThrowIfNull(report);
        ArgumentNullException.ThrowIfNull(configuration);

        var siteUrl = configuration[PublicUrl.ConfigKey];
        var jobKey = configuration[JobsController.KeySetting];

        return
        [
            new(
                "Ödeme (iyzico)",
                report.PaymentsConfigured && report.PaymentsLive,
                !report.PaymentsConfigured
                    ? "Anahtarlar girilmemiş: müşteriler sipariş verebilir ama ödeme yapamaz."
                    : report.PaymentsLive
                        ? "Canlı modda; gerçek ödeme alınıyor."
                        : "Test modunda (sandbox): gerçek ödeme alınmaz. Yayında canlı anahtarlar ve canlı adres ayarlanmalı."),
            new(
                "Ürün görselleri (Cloudinary)",
                report.ImagesInCloud,
                report.ImagesInCloud
                    ? "Görseller Cloudinary'de saklanıyor."
                    : "Cloudinary ayarlı değil; görseller bu bilgisayardaki klasöre yazılıyor (sadece geliştirme için)."),
            new(
                "Yasal metinler",
                report.MissingLegal.Count == 0,
                report.MissingLegal.Count == 0
                    ? "Beş metnin de Türkçe ve İngilizcesi dolu."
                    : "Eksik: " + string.Join(", ", report.MissingLegal.Select(k => LegalPages.For(k).AdminTitle)) + ". Avukat ya da mali müşavirin onayladığı metinleri girin.",
                "Legal",
                "Yasal metinlere git"),
            new(
                "Kargo ücretleri",
                report.UneditedShippingZones.Count == 0,
                report.UneditedShippingZones.Count == 0
                    ? "Tüm bölgelerin ücretleri kaydedildi."
                    : "Hâlâ örnek ücretle duran bölgeler: " + string.Join(", ", report.UneditedShippingZones) + ". Ücret doğruysa bir kez Kaydet'e basmanız yeter.",
                "Shipping",
                "Kargo ücretlerine git"),
            new(
                "Yayındaki ürünler",
                report.PublishedProducts > 0,
                report.PublishedProducts > 0 ? $"{report.PublishedProducts} ürün yayında." : "Henüz yayında ürün yok.",
                "Products",
                "Ürünlere git"),
            new(
                "Hakkımızda",
                report.HasAbout,
                report.HasAbout
                    ? "Hikâyeniz Türkçe ve İngilizce yayında."
                    : "Hikâyenizi yazın: müşteriler el emeğinin arkasındaki kişiyi görmek ister. Boşken sayfa ve menü bağlantısı gizlenir.",
                "SiteContent",
                "Site içeriğine git"),
            new(
                "İletişim bilgileri",
                report.HasContact,
                report.HasContact
                    ? "WhatsApp / e-posta ayarlı; iletişim sayfasında ve ürünlerde görünüyor."
                    : "WhatsApp numarası ya da e-posta girilmemiş. İletişim formu yine çalışır ama hızlı soru düğmeleri görünmez.",
                "SiteContent",
                "Site içeriğine git"),
            new(
                "E-posta bildirimleri",
                report.EmailLive && report.HasSellerEmail,
                !report.EmailLive
                    ? "SMTP ayarlı değil: sipariş onayı, kargo ve teklif e-postaları gitmiyor (kuyrukta bekliyor). Hosting'de \"Email:*\" ayarlarını girin."
                    : report.HasSellerEmail
                        ? "Müşteri e-postaları gidiyor; yeni sipariş, mesaj, talep ve yorumlar size de bildiriliyor."
                        : "Müşteri e-postaları gidiyor ama size bildirim gidecek adres yok. Site içeriğinde iletişim e-postası girin.",
                "Emails",
                "E-postalara git"),
            new(
                "İki adımlı doğrulama",
                twoFactorEnabled,
                twoFactorEnabled
                    ? "Hesabınız telefon koduyla korunuyor."
                    : "Açık değil. Şifreniz ele geçse bile hesabınızın korunması için açın.",
                "Security",
                "Güvenlik ayarlarına git"),
            new(
                "Site adresi",
                Uri.TryCreate(siteUrl, UriKind.Absolute, out var site) && site.Scheme == Uri.UriSchemeHttps,
                string.IsNullOrWhiteSpace(siteUrl)
                    ? "Hosting'de \"Site:PublicBaseUrl\" ayarlanmamış (ör. https://crochetsweett.com). Arama motorları ve paylaşım bağlantıları için gerekli."
                    : siteUrl),
            new(
                "Zamanlanmış bakım",
                jobKey is { Length: >= MinimumJobKeyLength },
                jobKey is { Length: >= MinimumJobKeyLength }
                    ? "Anahtar ayarlı. Hosting'in cron'u /jobs/maintenance adresini saatte bir çağırmalı."
                    : "Hosting'de \"Jobs:Key\" ayarlanmamış: yarım kalan ödemeler tekrar sorulmaz, ödenmeyen siparişler iptal edilmez, eski sepetler silinmez."),
        ];
    }
}
