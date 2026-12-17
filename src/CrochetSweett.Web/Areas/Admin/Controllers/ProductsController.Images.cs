using System.Globalization;
using CrochetSweett.Domain.Common;
using Microsoft.AspNetCore.Mvc;

namespace CrochetSweett.Web.Areas.Admin.Controllers;

/// <summary>
/// Fotoğraflar: birden çok fotoğrafı tek seferde yükleme ve sitede gösterilecek bölgeyi (4:5 çerçeve) seçme.
/// Kırpma tarayıcıda seçilir (admin-crop.js) ve "x,y,genişlik,yükseklik" oranı olarak gönderilir; fotoğrafın aslı saklanır.
/// </summary>
public sealed partial class ProductsController
{
    /// <summary>Tek istekte en çok bu kadar bayt (tarayıcı fotoğrafları yüklemeden önce küçültür).</summary>
    public const int MaxPhotosBytes = 60 * 1024 * 1024;

    [HttpPost]
    [RequestSizeLimit(MaxPhotosBytes)]
    [RequestFormLimits(MultipartBodyLengthLimit = MaxPhotosBytes)]
    public async Task<IActionResult> UploadImages(int id, string? version, List<IFormFile>? photos, List<string>? crops, CancellationToken cancellationToken)
    {
        var files = (photos ?? []).Where(f => f.Length > 0).ToList();
        if (files.Count == 0)
        {
            ModelState.AddModelError("Image", "En az bir fotoğraf seçin.");
            return await EditPageAsync(id, null, null, cancellationToken);
        }

        var current = version ?? string.Empty;
        var failed = new List<string>();
        var added = 0;
        for (var i = 0; i < files.Count; i++)
        {
            var file = files[i];
            await using var stream = file.OpenReadStream();
            var result = await products.AddImageAsync(id, stream, file.FileName, current, CropText.Parse(crops?.ElementAtOrDefault(i)), cancellationToken);
            if (result.IsNotFound)
            {
                return NotFound();
            }

            if (result.IsConcurrencyConflict && added == 0)
            {
                // Sayfa açıkken ürün başka yerde değişti: güncel hali gösterilir, hiçbir şey yüklenmemiştir.
                Apply(result);
                return await EditPageAsync(id, null, null, cancellationToken);
            }

            if (result.Succeeded)
            {
                added++;
            }
            else
            {
                failed.Add(file.FileName + " (" + string.Join(" ", result.Errors.Values) + ")");
            }

            // Her eklemede ürünün sürümü değişir; sonraki fotoğraf güncel sürümle eklenir.
            current = (await products.GetAsync(id, cancellationToken))?.Version ?? current;
        }

        Flash(failed.Count == 0
            ? (added == 1 ? "Fotoğraf eklendi." : string.Create(CultureInfo.InvariantCulture, $"{added} fotoğraf eklendi."))
            : "Yüklenemeyen fotoğraf: " + string.Join(", ", failed));
        return Redirect(Url.Action(nameof(Edit), new { id }) + "#" + ProductSections.Images);
    }

    /// <summary>Sürükle-bırak ya da "Kapak yap": görsellerin yeni sırası (ilk görsel kapak).</summary>
    [HttpPost]
    public async Task<IActionResult> ReorderImages(int id, List<int>? order, string? version, string? message, CancellationToken cancellationToken)
    {
        var result = await products.ReorderImagesAsync(id, order ?? [], version ?? string.Empty, cancellationToken);
        if (result.IsNotFound)
        {
            return NotFound();
        }

        if (Apply(result))
        {
            Flash(string.Equals(message, "cover", StringComparison.Ordinal) ? "Kapak fotoğrafı değişti." : "Fotoğraf sırası kaydedildi.");
            return Redirect(Url.Action(nameof(Edit), new { id }) + "#" + ProductSections.Images);
        }

        return await EditPageAsync(id, null, null, cancellationToken);
    }

    [HttpPost]
    public async Task<IActionResult> CropImage(int id, int imageId, string? crop, string? version, CancellationToken cancellationToken)
    {
        var result = await products.SetImageCropAsync(id, imageId, CropText.Parse(crop), version ?? string.Empty, cancellationToken);
        if (result.IsNotFound)
        {
            return NotFound();
        }

        if (Apply(result))
        {
            Flash("Fotoğrafın görünen bölgesi kaydedildi.");
            return Redirect(Url.Action(nameof(Edit), new { id }) + "#" + ProductSections.Images);
        }

        return await EditPageAsync(id, null, null, cancellationToken);
    }
}

/// <summary>Kırpma çerçevesinin formdaki yazımı: "x,y,genişlik,yükseklik" (oran, nokta ondalık). Boş ya da bozuksa null.</summary>
public static class CropText
{
    public static ImageCrop? Parse(string? text)
    {
        var parts = (text ?? string.Empty).Split(',', StringSplitOptions.TrimEntries);
        if (parts.Length != 4)
        {
            return null;
        }

        var values = new decimal[4];
        for (var i = 0; i < 4; i++)
        {
            if (!decimal.TryParse(parts[i], NumberStyles.Number, CultureInfo.InvariantCulture, out values[i]))
            {
                return null;
            }
        }

        return ImageCrop.From(values[0], values[1], values[2], values[3]);
    }

    public static string Format(ImageCrop? crop) =>
        crop is null
            ? string.Empty
            : string.Join(",", new[] { crop.X, crop.Y, crop.Width, crop.Height }.Select(v => v.ToString("0.#####", CultureInfo.InvariantCulture)));
}
