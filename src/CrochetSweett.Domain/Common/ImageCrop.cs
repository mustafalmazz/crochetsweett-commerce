namespace CrochetSweett.Domain.Common;

/// <summary>
/// Fotoğrafın sitede gösterilecek bölgesi; görselin genişlik/yüksekliğine göre oran (0–1). Satıcı yüklerken sitenin
/// kart oranında (4:5) bir çerçeve seçer; her boyutta (küçük resim, kart, galeri, bulanık ön görüntü) aynı bölge
/// kullanılır, böylece fotoğraf yüklenirken kaymaz. Oran olarak saklanır: görselin piksel boyutu ve döndürmesinden bağımsızdır.
/// </summary>
public sealed record ImageCrop
{
    /// <summary>Çerçevenin bir kenarı görselin en az bu oranı kadar olmalı (aşırı yakınlaştırmada bulanıklaşmasın).</summary>
    public const decimal MinSize = 0.05m;

    public ImageCrop(decimal x, decimal y, decimal width, decimal height)
    {
        const decimal tolerance = 0.0001m;
        if (x < 0 || y < 0 || width < MinSize || height < MinSize || x + width > 1 + tolerance || y + height > 1 + tolerance)
        {
            throw new DomainException("Kırpma çerçevesi fotoğrafın dışına taşıyor.");
        }

        X = Math.Round(x, 5);
        Y = Math.Round(y, 5);
        Width = Math.Round(Math.Min(width, 1 - X), 5);
        Height = Math.Round(Math.Min(height, 1 - Y), 5);
    }

    public decimal X { get; }

    public decimal Y { get; }

    public decimal Width { get; }

    public decimal Height { get; }

    /// <summary>Dört değer de doluysa kırpma, hiçbiri yoksa null; eksik/bozuk değerler de null sayılır (fotoğraf ortadan kırpılır).</summary>
    public static ImageCrop? From(decimal? x, decimal? y, decimal? width, decimal? height)
    {
        if (x is not { } cx || y is not { } cy || width is not { } cw || height is not { } ch)
        {
            return null;
        }

        try
        {
            return new ImageCrop(cx, cy, cw, ch);
        }
        catch (DomainException)
        {
            return null;
        }
    }
}
