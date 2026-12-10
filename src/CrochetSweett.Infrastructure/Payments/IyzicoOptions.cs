namespace CrochetSweett.Infrastructure.Payments;

/// <summary>
/// "Iyzico" ayar bölümü. Anahtarlar asla repoya yazılmaz: geliştirmede user-secrets, canlıda hosting ortam değişkenleri.
/// BaseUrl varsayılanı sandbox'tır; canlıda https://api.iyzipay.com yapılır.
/// </summary>
public sealed class IyzicoOptions
{
    public const string SectionName = "Iyzico";

    public const string SandboxBaseUrl = "https://sandbox-api.iyzipay.com";

    public string? ApiKey { get; set; }

    public string? SecretKey { get; set; }

    public string BaseUrl { get; set; } = SandboxBaseUrl;

    public bool Configured => !string.IsNullOrWhiteSpace(ApiKey) && !string.IsNullOrWhiteSpace(SecretKey);
}
