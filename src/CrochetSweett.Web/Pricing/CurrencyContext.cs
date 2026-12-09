using System.Globalization;
using CrochetSweett.Domain.Common;
using CrochetSweett.Web.Localization;

namespace CrochetSweett.Web.Pricing;

/// <summary>İstekteki ziyaretçinin gördüğü para birimi.</summary>
public interface ICurrencyContext
{
    Currency Current { get; }
}

/// <summary>
/// Öncelik: ziyaretçinin seçtiği para birimi (cookie) → dil TR ise TRY → USD.
/// Para birimi dilden bağımsızdır; Türkçe okuyan biri USD ile alışveriş yapabilir.
/// </summary>
public sealed class CurrencyContext(IHttpContextAccessor httpContextAccessor) : ICurrencyContext
{
    public const string CookieName = "cs_currency";

    public static readonly IReadOnlyList<Currency> Offered = [Currency.USD, Currency.EUR, Currency.TRY];

    public Currency Current
    {
        get
        {
            var cookie = httpContextAccessor.HttpContext?.Request.Cookies[CookieName];
            if (TryParse(cookie, out var chosen))
            {
                return chosen;
            }

            return string.Equals(CultureInfo.CurrentUICulture.TwoLetterISOLanguageName, SiteCultures.Turkish, StringComparison.OrdinalIgnoreCase)
                ? Currency.TRY
                : Currency.USD;
        }
    }

    /// <summary>Sadece sitede sunulan para birimlerini kabul eder; sayısal değerleri reddeder.</summary>
    public static bool TryParse(string? value, out Currency currency)
    {
        currency = default;
        if (string.IsNullOrWhiteSpace(value) || !char.IsLetter(value[0]))
        {
            return false;
        }

        return Enum.TryParse(value, ignoreCase: true, out currency) && Offered.Contains(currency);
    }
}
