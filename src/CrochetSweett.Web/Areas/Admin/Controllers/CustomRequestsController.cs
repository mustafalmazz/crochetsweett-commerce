using CrochetSweett.Application.Engagement;
using CrochetSweett.Domain.Engagement;
using Microsoft.AspNetCore.Mvc;

namespace CrochetSweett.Web.Areas.Admin.Controllers;

/// <summary>
/// Özel sipariş talepleri: liste (Açık/Kapalı/Tümü), detay, durum ve satıcı notu (müşteri görmez), fiyat teklifi
/// (müşteriye gizli bağlantıyla gider; müşteri adresini girip öder ve normal sipariş oluşur).
/// </summary>
public sealed class CustomRequestsController(IEngagementAdminService engagement) : AdminControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Index(CustomRequestFilter filter = CustomRequestFilter.Open, CancellationToken cancellationToken = default) =>
        View(new CustomRequestListPage(filter, await engagement.ListRequestsAsync(filter, cancellationToken), await engagement.CountsAsync(cancellationToken)));

    [HttpGet]
    public async Task<IActionResult> Detail(int id, CancellationToken cancellationToken)
    {
        var detail = await engagement.GetRequestAsync(id, cancellationToken);
        return detail is null ? NotFound() : View(new CustomRequestPage(detail, detail.Status, detail.SellerNote));
    }

    [HttpPost]
    public async Task<IActionResult> Quote(int id, QuoteInput input, string? version, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        var result = await engagement.SaveQuoteAsync(id, input, version, cancellationToken);
        if (result.IsNotFound)
        {
            return NotFound();
        }

        if (AdminMessages.Apply(ModelState, result))
        {
            Flash(input.Notify ? "Teklif kaydedildi ve müşteriye e-postayla gönderiliyor." : "Teklif kaydedildi. Bağlantıyı kopyalayıp müşteriye gönderebilirsiniz.");
            return RedirectToAction(nameof(Detail), new { id });
        }

        var detail = await engagement.GetRequestAsync(id, cancellationToken);
        if (detail is null)
        {
            return NotFound();
        }

        return View(nameof(Detail), new CustomRequestPage(detail, detail.Status, detail.SellerNote) { Quote = result.IsConcurrencyConflict ? null : input });
    }

    [HttpPost]
    public async Task<IActionResult> Update(int id, CustomRequestStatus status, string? sellerNote, string? version, CancellationToken cancellationToken)
    {
        var result = await engagement.UpdateRequestAsync(id, status, sellerNote, version, cancellationToken);
        if (result.IsNotFound)
        {
            return NotFound();
        }

        if (AdminMessages.Apply(ModelState, result))
        {
            Flash("Talep kaydedildi.");
            return RedirectToAction(nameof(Detail), new { id });
        }

        var detail = await engagement.GetRequestAsync(id, cancellationToken);
        if (detail is null)
        {
            return NotFound();
        }

        // Çakışmada güncel veri; diğer hatalarda (ör. not çok uzun) kullanıcının girdisi korunur.
        return result.IsConcurrencyConflict
            ? View(nameof(Detail), new CustomRequestPage(detail, detail.Status, detail.SellerNote))
            : View(nameof(Detail), new CustomRequestPage(detail, status, sellerNote));
    }
}

public sealed record CustomRequestListPage(CustomRequestFilter Filter, IReadOnlyList<CustomRequestListItem> Items, EngagementCounts Counts);

/// <summary>Detay sayfası: kayıt + formda gösterilecek durum ve not.</summary>
public sealed record CustomRequestPage(CustomRequestDetail Detail, CustomRequestStatus Status, string? SellerNote)
{
    /// <summary>Hatalı teklif formunda kullanıcının girdisi.</summary>
    public QuoteInput? Quote { get; init; }
}

/// <summary>Özel sipariş durumlarının Türkçe adları ve rozet renkleri.</summary>
public static class CustomRequestLabels
{
    public static string Of(CustomRequestStatus status) => status switch
    {
        CustomRequestStatus.New => "Yeni",
        CustomRequestStatus.InDiscussion => "Görüşülüyor",
        CustomRequestStatus.Accepted => "Anlaşıldı",
        _ => "Kapandı",
    };

    public static string Badge(CustomRequestStatus status) => status switch
    {
        CustomRequestStatus.New => "badge--sun",
        CustomRequestStatus.InDiscussion => "badge--berry",
        CustomRequestStatus.Accepted => "badge--sage",
        _ => "badge--paper",
    };

    /// <summary>wa.me bağlantısı için telefondan sadece rakamlar ("00" ülke öneki atılır). Rakam yoksa null.</summary>
    public static string? WhatsAppDigits(string? phone)
    {
        if (string.IsNullOrWhiteSpace(phone))
        {
            return null;
        }

        var digits = new string([.. phone.Where(char.IsAsciiDigit)]);
        if (digits.StartsWith("00", StringComparison.Ordinal))
        {
            digits = digits[2..];
        }

        return digits.Length == 0 ? null : digits;
    }
}
