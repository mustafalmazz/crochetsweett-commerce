using CrochetSweett.Application.Engagement;
using Microsoft.AspNetCore.Mvc;

namespace CrochetSweett.Web.Areas.Admin.Controllers;

/// <summary>İletişim formundan gelen mesajlar: "Yeni" ve "Yanıtlandı" sekmeleri, detay ve işaretleme.</summary>
public sealed class MessagesController(IEngagementAdminService engagement) : AdminControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Index(bool handled = false, CancellationToken cancellationToken = default) =>
        View(new MessageListPage(handled, await engagement.ListMessagesAsync(handled, cancellationToken), await engagement.CountsAsync(cancellationToken)));

    [HttpGet]
    public async Task<IActionResult> Detail(int id, CancellationToken cancellationToken)
    {
        var message = await engagement.GetMessageAsync(id, cancellationToken);
        return message is null ? NotFound() : View(message);
    }

    [HttpPost]
    public async Task<IActionResult> Handled(int id, bool handled, CancellationToken cancellationToken)
    {
        var result = await engagement.SetMessageHandledAsync(id, handled, cancellationToken);
        if (result.IsNotFound)
        {
            return NotFound();
        }

        if (!Apply(result))
        {
            var message = await engagement.GetMessageAsync(id, cancellationToken);
            return message is null ? NotFound() : View(nameof(Detail), message);
        }

        Flash(handled ? "Mesaj yanıtlandı olarak işaretlendi." : "Mesaj yeniye geri alındı.");
        return RedirectToAction(nameof(Detail), new { id });
    }
}

public sealed record MessageListPage(bool Handled, IReadOnlyList<ContactMessageView> Messages, EngagementCounts Counts);

/// <summary>Liste özetleri için kısa metin yardımcıları.</summary>
public static class AdminText
{
    /// <summary>Boşlukları tek aralığa indirip ilk <paramref name="maxLength"/> karakteri alır; kesildiyse "…" ekler.</summary>
    public static string Excerpt(string? text, int maxLength = 100)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return string.Empty;
        }

        var flat = string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        return flat.Length <= maxLength ? flat : flat[..maxLength].TrimEnd() + "…";
    }
}
