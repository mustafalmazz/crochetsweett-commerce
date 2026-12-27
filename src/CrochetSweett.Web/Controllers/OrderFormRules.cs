using CrochetSweett.Application.Shopping;
using CrochetSweett.Domain.Common;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.Extensions.Localization;

namespace CrochetSweett.Web.Controllers;

/// <summary>Ödeme ve teklif sayfalarının ortak formu için ülkeye bağlı kurallar.</summary>
internal static class OrderFormRules
{
    /// <summary>Türkiye'de il ve ilçe listeden seçilir; kargo ilçe olmadan teslim edilemez.</summary>
    public static bool IsTurkey(string? countryCode) =>
        string.Equals(countryCode?.Trim(), "TR", StringComparison.OrdinalIgnoreCase);

    /// <summary>Kargonun posta kodu olmadan teslim edemediği ülkeler. Türkiye'de ve posta kodu kullanmayan ülkelerde alan isteğe bağlıdır.</summary>
    private static readonly HashSet<string> PostalCodeCountries = new(StringComparer.OrdinalIgnoreCase)
    {
        "US", "CA", "GB", "AU", "NZ", "JP", "KR", "SG", "IL", "IN", "BR", "MX",
        "AT", "BE", "BG", "CH", "CY", "CZ", "DE", "DK", "EE", "ES", "FI", "FR", "GR", "HR", "HU", "IS", "IT", "LI", "LT", "LU", "LV", "MT", "NL", "NO", "PL", "PT", "RO", "SE", "SI", "SK",
    };

    public static bool NeedsPostalCode(string? countryCode) => PostalCodeCountries.Contains(countryCode?.Trim() ?? string.Empty);

    /// <summary>
    /// Alan kurallarından sonra çalışır: ülke listede olmalı; Türkiye'de il ve ilçe, ABD ve Kanada'da eyalet listeden olmalı; posta kodu kullanan ülkelerde posta kodu dolu olmalı.
    /// Listede bulunan değerler listedeki yazımına çevrilir ("istanbul" → "İstanbul", "california" → "CA").
    /// </summary>
    public static void Check(CheckoutForm form, string prefix, ModelStateDictionary modelState, IStringLocalizer localizer)
    {
        void Fail(string field, string messageKey) => modelState.AddModelError(prefix + "." + field, localizer[messageKey].Value);

        if (!string.IsNullOrWhiteSpace(form.CountryCode) && Countries.Find(form.CountryCode) is null)
        {
            Fail(nameof(CheckoutForm.CountryCode), "Validation.Country");
        }

        if (string.IsNullOrWhiteSpace(form.PostalCode) && NeedsPostalCode(form.CountryCode))
        {
            Fail(nameof(CheckoutForm.PostalCode), "Validation.Required");
        }

        if (IsTurkey(form.CountryCode))
        {
            var province = TurkishProvinces.Find(form.City);
            if (province is null)
            {
                if (!string.IsNullOrWhiteSpace(form.City))
                {
                    Fail(nameof(CheckoutForm.City), "Validation.FromList");
                }
            }
            else
            {
                form.City = province.Name;
            }

            if (string.IsNullOrWhiteSpace(form.Region))
            {
                Fail(nameof(CheckoutForm.Region), "Validation.Required");
            }
            else if (province is not null)
            {
                form.Region = province.FindDistrict(form.Region);
                if (form.Region is null)
                {
                    Fail(nameof(CheckoutForm.Region), "Validation.FromList");
                }
            }
        }
        else if (CountryStates.For(form.CountryCode).Count > 0)
        {
            var state = CountryStates.Find(form.CountryCode, form.Region);
            if (state is null)
            {
                Fail(nameof(CheckoutForm.Region), string.IsNullOrWhiteSpace(form.Region) ? "Validation.Required" : "Validation.FromList");
            }
            else
            {
                form.Region = state.Code;
            }
        }
    }
}

/// <summary>
/// Ülkeye bağlı parçalar: şehir ve ilçe/eyalet alanları, düğmedeki tutar, telefondaki kapalı özetin tutarı ve gönderim uyarısı.
/// Ülke değişince toplamlarla aynı yanıtta gelir ve yerlerine konur (htmx out-of-band, Views/Shared/_OrderLive.cshtml).
/// Place: formdaki alanların o anki türü (<see cref="PlaceFieldModel.Kind"/>); tür değişmediyse yazılanlar silinmesin diye alanlar yenilenmez.
/// </summary>
public sealed record OrderLiveModel(string TotalsView, object Totals, string? CountryCode, Money? Total, bool ShipsToCountry, Money? FoldSubtotal, string? Place)
{
    private string Kind => PlaceFieldModel.KindOf(CountryCode);

    /// <summary>Ödeme sayfasındaki ürün satırları: ülkeyle fiyatlar da değişir. Teklif sayfasında null (fiyatı satıcı belirler).</summary>
    public SummaryLinesModel? Lines { get; init; }

    public bool RegionChanges => !string.Equals(Place, Kind, StringComparison.Ordinal);

    /// <summary>Şehir yalnızca Türkiye'ye geçerken ya da Türkiye'den çıkarken değişir (liste ile yazı alanı arasında).</summary>
    public bool CityChanges => RegionChanges && (OrderFormRules.IsTurkey(Place) || OrderFormRules.IsTurkey(CountryCode));
}

/// <summary>Şehir ve ilçe/eyalet alanları (Views/Shared/_CityField.cshtml, _RegionField.cshtml).</summary>
public sealed record PlaceFieldModel(string? CountryCode, string? City, string? Region, bool OutOfBand)
{
    public const string Free = "-";

    public string Kind => KindOf(CountryCode);

    /// <summary>TR, US, CA: listeden seçim. Diğer ülkeler ("-"): elle yazılır.</summary>
    public static string KindOf(string? countryCode) =>
        OrderFormRules.IsTurkey(countryCode) || CountryStates.For(countryCode).Count > 0 ? countryCode!.Trim().ToUpperInvariant() : Free;
}
