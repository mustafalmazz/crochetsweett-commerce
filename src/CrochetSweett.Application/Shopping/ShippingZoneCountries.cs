using CrochetSweett.Application.Common;

namespace CrochetSweett.Application.Shopping;

/// <summary>Admin: bir kargo bölgesinin kapsadığı ülkeler (ülke adıyla seçilir, kodlar burada tutulur).</summary>
public interface IShippingZoneCountryService
{
    /// <summary>
    /// Bölgenin ülkelerini değiştirir. Ülke başka bir bölgede ise, "diğer ülkeler" bölgesi için ya da liste boşsa hata döner.
    /// </summary>
    Task<OperationResult> SaveCountriesAsync(int zoneId, IReadOnlyList<string> countryCodes, CancellationToken cancellationToken = default);
}
