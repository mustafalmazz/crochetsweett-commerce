using CrochetSweett.Application.Content;
using CrochetSweett.Domain.Content;
using CrochetSweett.Web.Content;
using Microsoft.AspNetCore.Mvc;

namespace CrochetSweett.Web.Areas.Admin.Controllers;

/// <summary>Yasal metinler: beş belgenin Türkçe ve İngilizce metni düz metin olarak girilir. Rota değeri (id) belge türüdür.</summary>
public sealed class LegalController(ILegalContentService legal) : AdminControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Index(CancellationToken cancellationToken) =>
        View(await legal.ListAsync(cancellationToken));

    [HttpGet]
    public async Task<IActionResult> Edit(LegalDocumentKind id, CancellationToken cancellationToken)
    {
        if (!Enum.IsDefined(id))
        {
            return NotFound();
        }

        var document = await legal.GetAsync(id, cancellationToken);
        return View(new LegalEditModel(LegalPages.For(id), document.BodyTr, document.BodyEn, document.Version));
    }

    [HttpPost]
    public async Task<IActionResult> Save(LegalDocumentKind id, string? bodyTr, string? bodyEn, string? version, CancellationToken cancellationToken)
    {
        if (!Enum.IsDefined(id))
        {
            return NotFound();
        }

        var result = await legal.SaveAsync(id, bodyTr, bodyEn, version, cancellationToken);
        if (result.IsNotFound)
        {
            return NotFound();
        }

        var page = LegalPages.For(id);
        if (!Apply(result))
        {
            return View("Edit", new LegalEditModel(page, bodyTr ?? string.Empty, bodyEn ?? string.Empty, version ?? string.Empty));
        }

        Flash($"\"{page.AdminTitle}\" kaydedildi.");
        return RedirectToAction(nameof(Index));
    }
}

/// <summary>Düzenleme formu: sayfa bilgisi, metinler ve eşzamanlılık belirteci.</summary>
public sealed record LegalEditModel(LegalPage Page, string BodyTr, string BodyEn, string Version);
