using CrochetSweett.Application.Catalog;
using CrochetSweett.Application.Content;
using Microsoft.AspNetCore.Mvc;

namespace CrochetSweett.Web.Areas.Admin.Controllers;

/// <summary>SSS: sık sorulan soruların Türkçe/İngilizce metinleri. Yeni ve düzenleme aynı formu kullanır (id yoksa yeni).</summary>
public sealed class FaqController(ISiteContentService content) : AdminControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Index(CancellationToken cancellationToken) =>
        View(await content.ListFaqForAdminAsync(cancellationToken));

    [HttpGet]
    public IActionResult Create() => View("Edit", new FaqEditPage(null, new FaqInput()));

    [HttpGet]
    public async Task<IActionResult> Edit(int id, CancellationToken cancellationToken)
    {
        var item = await content.GetFaqAsync(id, cancellationToken);
        return item is null
            ? NotFound()
            : View(new FaqEditPage(id, new FaqInput
            {
                QuestionTr = item.QuestionTr,
                QuestionEn = item.QuestionEn,
                AnswerTr = item.AnswerTr,
                AnswerEn = item.AnswerEn,
                SortOrder = item.SortOrder,
            }));
    }

    [HttpPost]
    public async Task<IActionResult> Save(int? id, FaqInput input, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        if (!ModelState.IsValid)
        {
            return View("Edit", new FaqEditPage(id, input));
        }

        var result = await content.SaveFaqAsync(id, input, cancellationToken);
        if (result.IsNotFound)
        {
            return NotFound();
        }

        if (!Apply(result))
        {
            return View("Edit", new FaqEditPage(id, input));
        }

        Flash(id is null ? "Soru eklendi." : "Soru kaydedildi.");
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    public async Task<IActionResult> Move(int id, MoveDirection direction, CancellationToken cancellationToken)
    {
        var result = await content.MoveFaqAsync(id, direction, cancellationToken);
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
        var result = await content.DeleteFaqAsync(id, cancellationToken);
        if (result.IsNotFound)
        {
            return NotFound();
        }

        if (!Apply(result))
        {
            TempData[FlashKey] = string.Join(" ", result.Errors.Values);
            return RedirectToAction(nameof(Index));
        }

        Flash("Soru silindi.");
        return RedirectToAction(nameof(Index));
    }
}

/// <summary>Düzenleme formu. Id null ise yeni soru.</summary>
public sealed record FaqEditPage(int? Id, FaqInput Input);
