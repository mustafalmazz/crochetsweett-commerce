using System.Globalization;
using CrochetSweett.Application.Shopping;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace CrochetSweett.Web.Areas.Admin.Controllers;

/// <summary>
/// Bölgeler ve kargo: üstte bütün bölgelerin ücretsiz kargo sınırı tek formda, altında her bölgenin fiyat farkı, ücreti ve ülkeleri.
/// Bölgeler (Türkiye, ABD, Kanada, İngiltere, Avrupa, Avustralya, dünya) sabittir.
/// </summary>
public sealed class ShippingController(IShippingAdminService shipping, IShippingZoneCountryService zoneCountries) : AdminControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Index(CancellationToken cancellationToken) =>
        View(new ShippingPageModel(await shipping.ListAsync(cancellationToken), null, null));

    /// <summary>Ücretsiz kargo sınırları: bütün bölgeler tek düğmeyle kaydedilir; bir satır hatalıysa hiçbiri kaydedilmez.</summary>
    [HttpPost]
    public async Task<IActionResult> SaveFreeLimits(List<FreeLimitRow>? limits, CancellationToken cancellationToken)
    {
        limits ??= [];
        for (var i = 0; i < limits.Count; i++)
        {
            var key = $"limits[{i}].AmountUsd";
            if (!limits[i].Enabled)
            {
                ModelState.Remove(key); // kapalı satırda kalan yazı hata sayılmaz
            }
            else if (limits[i].AmountUsd is null && ModelState.GetFieldValidationState(key) != ModelValidationState.Invalid)
            {
                ModelState.AddModelError(key, "Tutarı yazın ya da anahtarı kapatın.");
            }
        }

        if (limits.Count == 0 || limits.DistinctBy(l => l.ZoneId).Count() != limits.Count)
        {
            return BadRequest();
        }

        if (ModelState.IsValid)
        {
            var result = await shipping.SaveFreeLimitsAsync(limits.ToDictionary(l => l.ZoneId, l => l.Enabled ? l.AmountUsd : null), cancellationToken);
            if (result.IsNotFound)
            {
                return NotFound();
            }

            if (result.Succeeded)
            {
                Flash(limits.Exists(l => l.Enabled) ? "Ücretsiz kargo sınırları kaydedildi." : "Ücretsiz kargo kapatıldı.");
                return RedirectToAction(nameof(Index));
            }

            foreach (var (zoneId, message) in result.Errors)
            {
                var row = limits.FindIndex(l => string.Equals(l.ZoneId.ToString(CultureInfo.InvariantCulture), zoneId, StringComparison.Ordinal));
                ModelState.AddModelError(row < 0 ? string.Empty : $"limits[{row}].AmountUsd", message);
            }
        }

        return View("Index", new ShippingPageModel(await shipping.ListAsync(cancellationToken), null, null, FailedLimits: limits));
    }

    /// <summary>Bölgenin ülkelerini ülke adlarıyla seçilen işaret kutularından kaydeder (kodlar formda gizli değer olarak gelir).</summary>
    [HttpPost]
    public async Task<IActionResult> SaveCountries(int id, string[]? countries, CancellationToken cancellationToken)
    {
        var result = await zoneCountries.SaveCountriesAsync(id, countries ?? [], cancellationToken);
        if (result.IsNotFound)
        {
            return NotFound();
        }

        if (!Apply(result))
        {
            return View("Index", new ShippingPageModel(await shipping.ListAsync(cancellationToken), null, null, id, countries ?? []));
        }

        var zones = await shipping.ListAsync(cancellationToken);
        Flash($"\"{zones.First(z => z.Id == id).Name}\" bölgesinin ülkeleri kaydedildi.");
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    public async Task<IActionResult> Save(int id, ShippingRateForm form, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(form);

        var result = ModelState.IsValid
            ? await shipping.SaveRateAsync(id, form.Amount, form.PricePercent, cancellationToken)
            : null;
        if (result?.IsNotFound == true)
        {
            return NotFound();
        }

        if (result is null || !Apply(result))
        {
            return View("Index", new ShippingPageModel(await shipping.ListAsync(cancellationToken), id, form));
        }

        var zones = await shipping.ListAsync(cancellationToken);
        Flash($"\"{zones.First(z => z.Id == id).Name}\" bölgesi kaydedildi.");
        return RedirectToAction(nameof(Index));
    }
}

/// <summary>Bir bölgenin ücret formu. Boş ücret kaydedilmez (servis "girilmeli" der).</summary>
public sealed class ShippingRateForm
{
    /// <summary>Türkiye'de TL, diğer bölgelerde dolar.</summary>
    public decimal? Amount { get; set; }

    /// <summary>Fiyat farkı (%); Türkiye formunda yoktur.</summary>
    public decimal? PricePercent { get; set; }
}

/// <summary>"Ücretsiz kargo" kartının bir satırı: bölge, anahtar ve sınır (Türkiye'de TL, diğerlerinde dolar). Anahtar kapalıysa tutar yok sayılır.</summary>
public sealed class FreeLimitRow
{
    public int ZoneId { get; set; }

    public bool Enabled { get; set; }

    public decimal? AmountUsd { get; set; }
}

/// <summary>Sayfa modeli. Kayıt başarısızsa hatalı bölgenin formu girilen değerlerle yeniden gösterilir.</summary>
public sealed record ShippingPageModel(
    IReadOnlyList<ShippingZoneAdminView> Zones,
    int? FailedZoneId,
    ShippingRateForm? FailedForm,
    int? FailedCountriesZoneId = null,
    IReadOnlyList<string>? FailedCountries = null,
    IReadOnlyList<FreeLimitRow>? FailedLimits = null);
