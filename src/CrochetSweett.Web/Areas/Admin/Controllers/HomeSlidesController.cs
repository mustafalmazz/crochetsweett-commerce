using CrochetSweett.Application.Catalog;
using CrochetSweett.Application.Content;
using CrochetSweett.Domain.Catalog;
using CrochetSweett.Domain.Content;
using Microsoft.AspNetCore.Mvc;

namespace CrochetSweett.Web.Areas.Admin.Controllers;

/// <summary>Ana sayfa vitrini: en fazla 3 görsel (fotoğraf, başlık, metin, düğme). Yeni ve düzenleme aynı formu kullanır.</summary>
public sealed class HomeSlidesController(
    IHomeSlideService slides,
    ICategoryAdminService categories,
    IProductAdminService products) : AdminControllerBase
{
    private const int MaxImageBytes = 16 * 1024 * 1024;

    [HttpGet]
    public async Task<IActionResult> Index(CancellationToken cancellationToken) =>
        View(await slides.ListForAdminAsync(cancellationToken));

    [HttpGet]
    public async Task<IActionResult> Create(CancellationToken cancellationToken)
    {
        var existing = await slides.ListForAdminAsync(cancellationToken);
        if (existing.Count >= HomeSlide.MaxSlides)
        {
            Flash($"Vitrinde en fazla {HomeSlide.MaxSlides} görsel olabilir. Yenisini eklemek için birini silin.");
            return RedirectToAction(nameof(Index));
        }

        return await EditViewAsync(null, null, new HomeSlideInput(), cancellationToken); // yeni görsel sona eklenir
    }

    [HttpGet]
    public async Task<IActionResult> Edit(int id, CancellationToken cancellationToken)
    {
        var slide = await slides.GetAsync(id, cancellationToken);
        return slide is null ? NotFound() : await EditViewAsync(id, slide.EditorUrl, slide.Input, cancellationToken);
    }

    [HttpPost]
    [RequestSizeLimit(MaxImageBytes)]
    public async Task<IActionResult> Save(int? id, HomeSlideInput input, IFormFile? image, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        string? thumb = null;
        if (id is { } existingId)
        {
            var slide = await slides.GetAsync(existingId, cancellationToken);
            if (slide is null)
            {
                return NotFound();
            }

            thumb = slide.EditorUrl;
        }

        if (!ModelState.IsValid)
        {
            return await EditViewAsync(id, thumb, input, cancellationToken);
        }

        var hasFile = image is { Length: > 0 };
        await using var stream = hasFile ? image!.OpenReadStream() : null;
        var result = id is { } slideId
            ? await slides.UpdateAsync(slideId, input, stream, hasFile ? image!.FileName : null, cancellationToken)
            : await slides.CreateAsync(input, stream, hasFile ? image!.FileName : null, cancellationToken);
        if (result.IsNotFound)
        {
            return NotFound();
        }

        if (!Apply(result))
        {
            return await EditViewAsync(id, thumb, input, cancellationToken);
        }

        Flash(id is null ? "Vitrin görseli eklendi." : "Vitrin görseli kaydedildi.");
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    public async Task<IActionResult> Move(int id, MoveDirection direction, CancellationToken cancellationToken)
    {
        var result = await slides.MoveAsync(id, direction, cancellationToken);
        if (result.IsNotFound)
        {
            return NotFound();
        }

        if (!Apply(result))
        {
            TempData[FlashKey] = string.Join(" ", result.Errors.Values);
        }

        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    public async Task<IActionResult> Delete(int id, CancellationToken cancellationToken)
    {
        var result = await slides.DeleteAsync(id, cancellationToken);
        if (result.IsNotFound)
        {
            return NotFound();
        }

        Flash("Vitrin görseli silindi.");
        return RedirectToAction(nameof(Index));
    }

    private async Task<IActionResult> EditViewAsync(int? id, string? thumbUrl, HomeSlideInput input, CancellationToken cancellationToken)
    {
        var categoryList = await categories.ListAsync(cancellationToken);
        var productList = await products.ListAsync(new ProductListFilter(Status: ProductStatus.Published), cancellationToken);
        return View("Edit", new HomeSlideEditPage(
            id,
            thumbUrl,
            input,
            [.. categoryList.Select(c => new SlideTarget(c.Id, c.NameTr + (c.IsVisible ? string.Empty : " (gizli)")))],
            [.. productList.OrderBy(p => p.NameTr, StringComparer.Create(System.Globalization.CultureInfo.GetCultureInfo("tr-TR"), true)).Select(p => new SlideTarget(p.Id, p.NameTr))]));
    }
}

/// <summary>Düzenleme formu. Id null ise yeni görsel (fotoğraf zorunlu).</summary>
public sealed record HomeSlideEditPage(
    int? Id,
    string? ThumbUrl,
    HomeSlideInput Input,
    IReadOnlyList<SlideTarget> Categories,
    IReadOnlyList<SlideTarget> Products);

public sealed record SlideTarget(int Id, string Name);
