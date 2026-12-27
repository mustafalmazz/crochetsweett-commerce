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
    /// <summary>Satıcının kendi yapabileceği maddeler.</summary>
    public IReadOnlyList<ReadinessItem> SellerItems => Readiness.Where(i => !i.Technical).ToList();

    /// <summary>Yayına alırken yazılımcının yapacağı maddeler (anahtarlar, hosting ayarları).</summary>
    public IReadOnlyList<ReadinessItem> TechnicalItems => Readiness.Where(i => i.Technical).ToList();

    public int ReadyCount => SellerItems.Count(i => i.Ok);

    /// <summary>Satıcı maddelerinin hepsi tamamsa liste panelde gösterilmez.</summary>
    public bool SellerReady => SellerItems.All(i => i.Ok);

    public SalesSummary? Sales { get; init; }

    public int RecentErrors { get; init; }

    /// <summary>Panelin "Yapılacaklar" listesi: sadece sayısı sıfırdan büyük işler.</summary>
    public IReadOnlyList<TodoItem> Todos => TodoList.Build(Counts.ToPrepare, Pending, RecentErrors, SellerItems.Count(i => !i.Ok));
}

/// <summary>Yapılacaklar satırı. <paramref name="Anchor"/> doluysa aynı sayfadaki bölüme kaydırır; değilse <paramref name="Controller"/> ekranına gider.</summary>
public sealed record TodoItem(string Icon, string Text, string? Controller = null, string? Filter = null, string? Problems = null, string? Anchor = null);

/// <summary>Satıcıya "şimdi ne yapmalıyım" cümleleri. Türkçede sayıdan sonra isim çoğul olmaz, bu yüzden tek cümle kalıbı yeter.</summary>
public static class TodoList
{
    public static IReadOnlyList<TodoItem> Build(int toPrepare, EngagementCounts pending, int recentErrors, int missingReadiness)
    {
        ArgumentNullException.ThrowIfNull(pending);
        var items = new List<TodoItem>();
        if (toPrepare > 0)
        {
            items.Add(new("orders", $"{Format(toPrepare)} sipariş hazırlanacak", "Orders", OrderFilter.ToPrepare.ToString()));
        }

        if (pending.UnhandledMessages > 0)
        {
            items.Add(new("messages", $"{Format(pending.UnhandledMessages)} mesaj yanıt bekliyor", "Messages"));
        }

        if (pending.NewRequests > 0)
        {
            items.Add(new("yarn", $"{Format(pending.NewRequests)} yeni özel sipariş talebi var", "CustomRequests"));
        }

        if (pending.PendingReviews > 0)
        {
            items.Add(new("star", $"{Format(pending.PendingReviews)} yorum onayınızı bekliyor", "Reviews"));
        }

        if (recentErrors > 0)
        {
            items.Add(new("alert", $"Son {DashboardController.ErrorDays} günde {Format(recentErrors)} sorun kaydedildi", "Activity", Problems: "true"));
        }

        if (missingReadiness > 0)
        {
            items.Add(new("list", $"Yayına hazırlık listesinde {Format(missingReadiness)} eksik var", Anchor: "readiness"));
        }

        return items;
    }

    private static string Format(int count) => count.ToString(System.Globalization.CultureInfo.InvariantCulture);
}

/// <summary>Controller: düzeltmenin yapıldığı admin ekranı (yoksa hosting ayarıdır, yayın rehberine bakılır).</summary>
public sealed record ReadinessItem(string Title, bool Ok, string Detail, string? Controller = null, string? LinkText = null, bool Technical = false);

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
                        : "Test modunda (sandbox): gerçek ödeme alınmaz. Yayında canlı anahtarlar ve canlı adres ayarlanmalı.",
                Technical: true),
            new(
                "Ürün görselleri (Cloudinary)",
                report.ImagesInCloud,
                report.ImagesInCloud
                    ? "Görseller Cloudinary'de saklanıyor."
                    : "Cloudinary ayarlı değil; görseller bu bilgisayardaki klasöre yazılıyor (sadece geliştirme için).",
                Technical: true),
            new(
                "Yasal metinler",
                report.MissingLegal.Count == 0,
                report.MissingLegal.Count == 0
                    ? "Beş metnin de Türkçe ve İngilizcesi dolu."
                    : "Eksik: " + string.Join(", ", report.MissingLegal.Select(k => LegalPages.For(k).AdminTitle)) + ". Avukat ya da mali müşavirin onayladığı metinleri girin.",
                "Legal",
                "Yasal metinlere git",
                Technical: true),
            new(
                "İşletme bilgileri",
                report.MissingBusiness.Count == 0,
                report.MissingBusiness.Count == 0
                    ? "Yasal metinlerde ve iletişim sayfasında kullanılıyor."
                    : "Eksik: " + string.Join(", ", report.MissingBusiness) + ". Bir kez yazmanız yeterli, bütün metinlere kendiliğinden yerleşir.",
                "SiteContent",
                "İşletme bilgilerine git"),
            new(
                "Kargo ücretleri",
                report.UneditedShippingZones.Count == 0,
                report.UneditedShippingZones.Count == 0
                    ? "Tüm bölgelerin ücretleri kaydedildi."
                    : "Hâlâ örnek ücretle duran bölgeler: " + string.Join(", ", report.UneditedShippingZones) + ". Ücret doğruysa bir kez Kaydet'e basmanız yeter.",
                "Shipping",
                "Kargo ücretlerine git"),
            new(
                "Satıştaki ürünler",
                report.PublishedProducts > 0,
                report.PublishedProducts > 0 ? $"{report.PublishedProducts} ürün satışta." : "Henüz satışta ürün yok. Bir ürün ekleyip fotoğrafını yükleyin ve \"Satışta\" yapın.",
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
                "E-postalara git",
                Technical: true),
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
                    : siteUrl,
                Technical: true),
            new(
                "Zamanlanmış bakım",
                jobKey is { Length: >= MinimumJobKeyLength },
                jobKey is { Length: >= MinimumJobKeyLength }
                    ? "Anahtar ayarlı. Hosting'in cron'u /jobs/maintenance adresini saatte bir çağırmalı."
                    : "Hosting'de \"Jobs:Key\" ayarlanmamış: yarım kalan ödemeler tekrar sorulmaz, ödenmeyen siparişler iptal edilmez, eski sepetler silinmez.",
                Technical: true),
        ];
    }
}
