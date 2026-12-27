using System.Globalization;
using CrochetSweett.Application.Shopping;
using CrochetSweett.Domain.Common;
using CrochetSweett.Web.Localization;

namespace CrochetSweett.Web.Pricing;

/// <summary>İstekteki ziyaretçinin gönderim ülkesi ve o ülkenin fiyat bölgesi.</summary>
public interface IMarketContext
{
    Task<VisitorMarket> GetAsync(CancellationToken cancellationToken = default);
}

public sealed record VisitorMarket(Country Country, Market Market)
{
    /// <summary>False: ülke bilinmiyor, ABD varsayıldı. Ödeme formunda ülke bu durumda seçili gelmez.</summary>
    public bool IsKnown { get; init; } = true;

    public Currency Currency => Market.Currency;
}

/// <summary>
/// Öncelik: ziyaretçinin seçtiği ülke (çerez) → sayfa Türkçeyse Türkiye → tarayıcı dilindeki ülke (en-GB → İngiltere) → ABD.
/// Tahmin sadece gezinirken geçerlidir; siparişte fiyat her zaman teslimat adresinin ülkesine göre hesaplanır.
/// </summary>
public sealed class MarketContext(IHttpContextAccessor httpContextAccessor, IMarketResolver markets) : IMarketContext
{
    public const string CookieName = "cs_country";

    private const string Turkey = "TR";
    private const string Fallback = "US";

    private Task<VisitorMarket>? _current;

    public Task<VisitorMarket> GetAsync(CancellationToken cancellationToken = default) => _current ??= ResolveAsync(cancellationToken);

    /// <summary>Seçilen ülkeyi bir yıl hatırlar. Listede olmayan kod yazılmaz.</summary>
    public static void Remember(HttpResponse response, string? countryCode)
    {
        ArgumentNullException.ThrowIfNull(response);
        if (Find(countryCode) is not { } country)
        {
            return;
        }

        response.Cookies.Append(CookieName, country.Code, new CookieOptions
        {
            Expires = DateTimeOffset.UtcNow.AddYears(1),
            HttpOnly = true,
            Secure = true,
            SameSite = SameSiteMode.Lax,
            IsEssential = true, // alışveriş için gerekli işlevsel tercih
        });
    }

    public static Country? Find(string? countryCode) => Countries.Find(countryCode?.Trim().ToUpperInvariant());

    private async Task<VisitorMarket> ResolveAsync(CancellationToken cancellationToken)
    {
        var request = httpContextAccessor.HttpContext?.Request;
        var country = Find(request?.Cookies[CookieName])
            ?? (string.Equals(CultureInfo.CurrentUICulture.TwoLetterISOLanguageName, SiteCultures.Turkish, StringComparison.OrdinalIgnoreCase)
                ? Find(Turkey)
                : FromBrowser(request));
        var known = country is not null;
        country ??= Find(Fallback)!;
        return new VisitorMarket(country, await markets.ForCountryAsync(country.Code, cancellationToken)) { IsKnown = known };
    }

    private static Country? FromBrowser(HttpRequest? request) => request?.GetTypedHeaders().AcceptLanguage?
        .OrderByDescending(l => l.Quality ?? 1.0)
        .Select(l => l.Value.Value?.Split('-') is { Length: > 1 } parts ? Find(parts[^1]) : null)
        .FirstOrDefault(c => c is not null);
}
