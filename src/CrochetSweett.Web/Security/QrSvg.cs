using System.Globalization;
using System.Text;
using Microsoft.AspNetCore.Html;
using QRCoder;

namespace CrochetSweett.Web.Security;

/// <summary>
/// Metni QR kodu olarak satır içi SVG'ye çevirir. CSP sıkı olduğu için kütüphanenin hazır çıktıları
/// (style niteliği / data: görsel) kullanılmaz: sadece fill niteliği taşıyan tek bir path üretilir.
/// </summary>
public static class QrSvg
{
    public static IHtmlContent Render(string text, string label)
    {
        ArgumentException.ThrowIfNullOrEmpty(text);

        using var generator = new QRCodeGenerator();
        using var data = generator.CreateQrCode(text, QRCodeGenerator.ECCLevel.M);
        var matrix = data.ModuleMatrix; // 4 modüllük sessiz kenar boşluğu dahil
        var size = matrix.Count;

        var path = new StringBuilder();
        for (var y = 0; y < size; y++)
        {
            var row = matrix[y];
            for (var x = 0; x < size; x++)
            {
                if (!row[x])
                {
                    continue;
                }

                // Yan yana koyu modüller tek dikdörtgen olur (path kısa kalır).
                var start = x;
                while (x + 1 < size && row[x + 1])
                {
                    x++;
                }

                path.Append(CultureInfo.InvariantCulture, $"M{start} {y}h{x - start + 1}v1h-{x - start + 1}z");
            }
        }

        var svg = string.Create(
            CultureInfo.InvariantCulture,
            $"<svg class=\"qr\" xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"0 0 {size} {size}\" role=\"img\" aria-label=\"{System.Net.WebUtility.HtmlEncode(label)}\" shape-rendering=\"crispEdges\"><rect width=\"{size}\" height=\"{size}\" fill=\"#ffffff\"/><path fill=\"#1F2A44\" d=\"{path}\"/></svg>");
        return new HtmlString(svg);
    }
}
