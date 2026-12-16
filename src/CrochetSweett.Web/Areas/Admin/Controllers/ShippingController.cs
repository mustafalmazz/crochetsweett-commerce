using CrochetSweett.Application.Shopping;
using CrochetSweett.Domain.Common;
using Microsoft.AspNetCore.Mvc;

namespace CrochetSweett.Web.Areas.Admin.Controllers;

/// <summary>
/// Kargo ücretleri: her bölge için üç para biriminde sabit ücret ve isteğe bağlı "şu tutarın üstü ücretsiz" sınırı.
/// Bölgeler (Türkiye, Avrupa, ABD-Kanada, dünya) sabittir; satıcı sadece ücretleri düzenler.
/// </summary>
public sealed class ShippingController(IShippingAdminService shipping, IShippingZoneCountryService zoneCountries) : AdminControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Index(CancellationToken cancellationToken) =>
        View(new ShippingPageModel(await shipping.ListAsync(cancellationToken), null, null));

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
    public async Task<IActionResult> Save(int id, ShippingRatesForm form, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(form);

        var result = ModelState.IsValid
            ? await shipping.SaveRatesAsync(id, form.ToRates(), cancellationToken)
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
        Flash($"\"{zones.First(z => z.Id == id).Name}\" kargo ücretleri kaydedildi.");
        return RedirectToAction(nameof(Index));
    }
}

/// <summary>Bir bölgenin formu. Boş ücret kaydedilmez (servis "girilmeli" der); boş sınır "sınır yok" demektir.</summary>
public sealed class ShippingRatesForm
{
    public decimal? AmountTRY { get; set; }

    public decimal? FreeAboveTRY { get; set; }

    public decimal? AmountUSD { get; set; }

    public decimal? FreeAboveUSD { get; set; }

    public decimal? AmountEUR { get; set; }

    public decimal? FreeAboveEUR { get; set; }

    public static ShippingRatesForm From(IReadOnlyList<ShippingRateInput> rates)
    {
        ArgumentNullException.ThrowIfNull(rates);
        ShippingRateInput? In(Currency c) => rates.FirstOrDefault(r => r.Currency == c);
        return new ShippingRatesForm
        {
            AmountTRY = In(Currency.TRY)?.Amount,
            FreeAboveTRY = In(Currency.TRY)?.FreeAbove,
            AmountUSD = In(Currency.USD)?.Amount,
            FreeAboveUSD = In(Currency.USD)?.FreeAbove,
            AmountEUR = In(Currency.EUR)?.Amount,
            FreeAboveEUR = In(Currency.EUR)?.FreeAbove,
        };
    }

    public IReadOnlyList<ShippingRateInput> ToRates() =>
    [
        new(Currency.TRY, AmountTRY, FreeAboveTRY),
        new(Currency.USD, AmountUSD, FreeAboveUSD),
        new(Currency.EUR, AmountEUR, FreeAboveEUR),
    ];
}

/// <summary>Sayfa modeli. Kayıt başarısızsa hatalı bölgenin formu girilen değerlerle yeniden gösterilir.</summary>
public sealed record ShippingPageModel(
    IReadOnlyList<ShippingZoneAdminView> Zones,
    int? FailedZoneId,
    ShippingRatesForm? FailedForm,
    int? FailedCountriesZoneId = null,
    IReadOnlyList<string>? FailedCountries = null);
