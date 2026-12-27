using CrochetSweett.Application.Common;
using CrochetSweett.Application.Content;
using CrochetSweett.Domain.Content;
using Microsoft.AspNetCore.Mvc;

namespace CrochetSweett.Web.Areas.Admin.Controllers;

/// <summary>
/// Site içeriği: Hakkımızda metni, Hakkımızda fotoğrafı iletişim ve işletme bilgileri tek sayfada, ayrı formlarda.
/// Her form profilin güncel Version'ını gönderir. Başarısız POST'ta sayfa yeniden gösterilir; doğrulama hatasında
/// kullanıcının girdisi korunur, çakışmada güncel veri gösterilir (başkasının değişikliği sessizce ezilmesin).
/// </summary>
public sealed class SiteContentController(ISiteContentService content) : AdminControllerBase
{
    private const int MaxImageBytes = (10 * 1024 * 1024) + (256 * 1024); // 10 MB dosya + form payı

    [HttpGet]
    public Task<IActionResult> Index(CancellationToken cancellationToken) => PageAsync(null, null, cancellationToken);

    [HttpPost]
    public Task<IActionResult> About(string? aboutTr, string? aboutEn, string? version, CancellationToken cancellationToken) =>
        RunAsync(
            "Hakkımızda metni kaydedildi.",
            () => content.SaveAboutAsync(aboutTr, aboutEn, version, cancellationToken),
            (aboutTr ?? string.Empty, aboutEn ?? string.Empty),
            null,
            cancellationToken);

    [HttpPost]
    [RequestSizeLimit(MaxImageBytes)]
    public async Task<IActionResult> UploadImage(string? version, IFormFile? image, int? focusX, int? focusY, CancellationToken cancellationToken)
    {
        if (image is null || image.Length == 0)
        {
            if (focusX is { } x && focusY is { } y)
            {
                // Yeni fotoğraf seçilmedi: sadece mevcut fotoğrafın odak noktası kaydedilir.
                return await RunAsync("Fotoğrafın odak noktası kaydedildi.", () => content.SetAboutFocusAsync(x, y, version, cancellationToken), null, null, cancellationToken);
            }

            ModelState.AddModelError("Image", "Bir görsel dosyası seçin.");
            return await PageAsync(null, null, cancellationToken);
        }

        return await RunAsync(
            "Hakkımızda fotoğrafı yüklendi.",
            async () =>
            {
                await using var stream = image.OpenReadStream();
                return await content.SetAboutImageAsync(stream, image.FileName, version, focusX ?? 50, focusY ?? 50, cancellationToken);
            },
            null,
            null,
            cancellationToken);
    }

    [HttpPost]
    public Task<IActionResult> RemoveImage(string? version, CancellationToken cancellationToken) =>
        RunAsync("Hakkımızda fotoğrafı kaldırıldı.", () => content.RemoveAboutImageAsync(version, cancellationToken), null, null, cancellationToken);

    [HttpPost]
    public Task<IActionResult> Contact(string? whatsApp, string? email, string? instagram, string? version, CancellationToken cancellationToken) =>
        RunAsync(
            "İletişim bilgileri kaydedildi.",
            () => content.SaveContactAsync(whatsApp, email, instagram, version, cancellationToken),
            null,
            (whatsApp ?? string.Empty, email ?? string.Empty, instagram ?? string.Empty),
            cancellationToken);

    [HttpPost]
    public async Task<IActionResult> Business(BusinessInfo business, string? version, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(business);
        var result = await content.SaveBusinessAsync(business, version, cancellationToken);
        if (AdminMessages.Apply(ModelState, result))
        {
            Flash("İşletme bilgileri kaydedildi.");
            return RedirectToAction(nameof(Index));
        }

        return await PageAsync(null, null, cancellationToken, result.IsConcurrencyConflict ? null : business);
    }

    private async Task<IActionResult> RunAsync(
        string successMessage,
        Func<Task<OperationResult>> operation,
        (string Tr, string En)? about,
        (string WhatsApp, string Email, string Instagram)? contact,
        CancellationToken cancellationToken)
    {
        var result = await operation();
        if (AdminMessages.Apply(ModelState, result))
        {
            Flash(successMessage);
            return RedirectToAction(nameof(Index));
        }

        // Çakışmada kullanıcının girdisi değil güncel veri gösterilir.
        return result.IsConcurrencyConflict
            ? await PageAsync(null, null, cancellationToken)
            : await PageAsync(about, contact, cancellationToken);
    }

    private async Task<IActionResult> PageAsync(
        (string Tr, string En)? about,
        (string WhatsApp, string Email, string Instagram)? contact,
        CancellationToken cancellationToken,
        BusinessInfo? business = null)
    {
        var profile = await content.GetProfileAsync(cancellationToken);
        return View("Index", new SiteContentPage(
            profile,
            about?.Tr ?? profile.AboutTr,
            about?.En ?? profile.AboutEn,
            contact?.WhatsApp ?? profile.WhatsAppNumber ?? string.Empty,
            contact?.Email ?? profile.ContactEmail ?? string.Empty,
            contact?.Instagram ?? profile.InstagramHandle ?? string.Empty,
            business ?? profile.Business));
    }
}

/// <summary>Sayfa verisi: kayıtlı profil + formlarda gösterilecek değerler (başarısız POST'ta kullanıcının girdisi).</summary>
public sealed record SiteContentPage(
    SiteProfileAdminView Profile,
    string AboutTr,
    string AboutEn,
    string WhatsApp,
    string Email,
    string Instagram,
    BusinessInfo Business);
