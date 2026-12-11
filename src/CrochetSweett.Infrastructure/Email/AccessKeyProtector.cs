using System.Security.Cryptography;
using Microsoft.AspNetCore.DataProtection;

namespace CrochetSweett.Infrastructure.Email;

/// <summary>
/// Sipariş ve teklif bağlantı anahtarlarını sunucu anahtarıyla şifreler (Data Protection). Veritabanı tek başına sızsa
/// bile bağlantılar çıkarılamaz. Anahtar halkası değişirse (kaybolursa) çözülemez: e-posta bağlantısız gider.
/// </summary>
internal sealed class AccessKeyProtector(IDataProtectionProvider provider)
{
    private readonly IDataProtector _protector = provider.CreateProtector("CrochetSweett.AccessKeys.v1");

    public string Protect(string key) => _protector.Protect(key);

    public string? TryUnprotect(string? protectedKey)
    {
        if (string.IsNullOrEmpty(protectedKey))
        {
            return null;
        }

        try
        {
            return _protector.Unprotect(protectedKey);
        }
        catch (CryptographicException)
        {
            return null;
        }
    }
}
