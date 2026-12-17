using CrochetSweett.Application.Catalog;
using Microsoft.AspNetCore.Mvc;

namespace CrochetSweett.Web.Areas.Admin.Controllers;

/// <summary>
/// ÖRNEK MODÜL (admin CRUD). Yeni admin ekranları bu kalıbı izler:
///  - GET: servis DTO'su → view. POST: DTO bind → servis → Apply(result) → başarılıysa Flash + RedirectToAction (PRG).
///  - Antiforgery global; [ValidateAntiForgeryToken] yazmaya gerek yok.
///  - Silme yok: kategori gizlenir (IsVisible). Ürünü olan kategori silinemez, eski siparişler bozulmasın.
/// </summary>
public sealed class CategoriesController(ICategoryAdminService categories) : AdminControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Index(CancellationToken cancellationToken) =>
        View(await categories.ListAsync(cancellationToken));

    [HttpGet]
    public IActionResult Create() => View("Edit", new CategoryInput());

    [HttpPost]
    public async Task<IActionResult> Create(CategoryInput input, CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid || !Apply(await categories.CreateAsync(input, cancellationToken)))
        {
            return View("Edit", input);
        }

        Flash($"\"{input.NameTr.Trim()}\" kategorisi eklendi.");
        return RedirectToAction(nameof(Index));
    }

    [HttpGet]
    public async Task<IActionResult> Edit(int id, CancellationToken cancellationToken)
    {
        var input = await categories.GetForEditAsync(id, cancellationToken);
        if (input is null)
        {
            return NotFound();
        }

        ViewData["Id"] = id;
        ViewData["CoverOptions"] = await categories.ListCoverOptionsAsync(id, cancellationToken);
        return View(input);
    }

    [HttpPost]
    public async Task<IActionResult> Edit(int id, CategoryInput input, CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid)
        {
            ViewData["Id"] = id;
            ViewData["CoverOptions"] = await categories.ListCoverOptionsAsync(id, cancellationToken);
            return View(input);
        }

        var result = await categories.UpdateAsync(id, input, cancellationToken);
        if (result.IsNotFound)
        {
            return NotFound();
        }

        if (!Apply(result))
        {
            ViewData["Id"] = id;
            ViewData["CoverOptions"] = await categories.ListCoverOptionsAsync(id, cancellationToken);
            return View(input);
        }

        Flash($"\"{input.NameTr.Trim()}\" kaydedildi.");
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    public async Task<IActionResult> Move(int id, MoveDirection direction, CancellationToken cancellationToken)
    {
        var result = await categories.MoveAsync(id, direction, cancellationToken);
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
}
