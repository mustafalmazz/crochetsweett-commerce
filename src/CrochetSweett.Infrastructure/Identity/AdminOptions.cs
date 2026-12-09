namespace CrochetSweett.Infrastructure.Identity;

/// <summary>
/// İlk admin hesabı. Değerler asla repoya yazılmaz: geliştirmede user-secrets, canlıda hosting ortam değişkenleri.
/// Admin oluşturulduktan sonra şifre panelden değiştirilir; bu ayarlar bir daha kullanılmaz.
/// </summary>
public sealed class AdminOptions
{
    public const string SectionName = "Admin";

    public string? Email { get; set; }

    public string? InitialPassword { get; set; }
}
