using CrochetSweett.Application.Shopping;
using CrochetSweett.Domain.Common;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.Extensions.Localization;

namespace CrochetSweett.Web.Controllers;

/// <summary>Ödeme ve teklif sayfalarının ortak formu için ülkeye bağlı kurallar.</summary>
internal static class OrderFormRules
{
    /// <summary>Türkiye'de kargo ilçe olmadan teslim edilemez; diğer ülkelerde bölge isteğe bağlıdır.</summary>
    public static bool NeedsDistrict(string? countryCode) =>
        string.Equals(countryCode?.Trim(), "TR", StringComparison.OrdinalIgnoreCase);

    /// <summary>Alan kurallarından sonra çalışır: ülke listede olmalı, Türkiye'de ilçe dolu olmalı.</summary>
    public static void Check(CheckoutForm form, string prefix, ModelStateDictionary modelState, IStringLocalizer localizer)
    {
        if (!string.IsNullOrWhiteSpace(form.CountryCode) && Countries.Find(form.CountryCode) is null)
        {
            modelState.AddModelError(prefix + "." + nameof(CheckoutForm.CountryCode), localizer["Validation.Country"].Value);
        }

        if (NeedsDistrict(form.CountryCode) && string.IsNullOrWhiteSpace(form.Region))
        {
            modelState.AddModelError(prefix + "." + nameof(CheckoutForm.Region), localizer["Validation.Required"].Value);
        }
    }
}

/// <summary>
/// Ülkeye bağlı parçalar: ilçe/eyalet etiketi, düğmedeki tutar, telefondaki kapalı özetin tutarı ve gönderim uyarısı.
/// Ülke değişince toplamlarla aynı yanıtta gelir ve yerlerine konur (htmx out-of-band, Views/Shared/_OrderLive.cshtml).
/// </summary>
public sealed record OrderLiveModel(string TotalsView, object Totals, string? CountryCode, Money? Total, bool ShipsToCountry, Money? FoldSubtotal);

/// <summary>Şehrin yanındaki alanın etiketi: Türkiye'de "İlçe", diğer ülkelerde isteğe bağlı eyalet/bölge.</summary>
public sealed record RegionLabelModel(string? CountryCode, bool OutOfBand);
