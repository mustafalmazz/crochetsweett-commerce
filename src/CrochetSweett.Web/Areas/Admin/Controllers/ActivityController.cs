using System.Globalization;
using CrochetSweett.Application.Activity;
using Microsoft.AspNetCore.Mvc;

namespace CrochetSweett.Web.Areas.Admin.Controllers;

/// <summary>Kayıtlar: kim, ne zaman, neyi değiştirdi. Sadece okunur; buradan kayıt silinemez ya da değiştirilemez.</summary>
public sealed class ActivityController(IActivityLog activity, TimeProvider time) : AdminControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Index(ActivityFilter filter, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(filter);

        // Elle bozulmuş adres (geçersiz tarih/kategori) hata değil, filtresiz liste gösterir.
        var query = new ActivityQuery(filter.Category, filter.Problems, filter.Query, filter.From, filter.To, filter.Page);
        var today = DateOnly.FromDateTime(time.GetUtcNow().ToOffset(ActivityLabels.TurkeyOffset).DateTime);
        return View(new ActivityListPage(filter, await activity.SearchAsync(query, cancellationToken), today));
    }
}

public sealed class ActivityFilter
{
    public ActivityCategory? Category { get; set; }

    /// <summary>Sadece uyarı ve hatalar.</summary>
    public bool Problems { get; set; }

    public string? Query { get; set; }

    public DateOnly? From { get; set; }

    public DateOnly? To { get; set; }

    public int Page { get; set; } = 1;

    public bool IsActive => Category is not null || Problems || !string.IsNullOrWhiteSpace(Query) || From is not null || To is not null;

    /// <summary>Sayfa bağlantıları için filtre değerleri.</summary>
    public Dictionary<string, string> RouteFor(int page)
    {
        var route = new Dictionary<string, string>(StringComparer.Ordinal) { ["page"] = page.ToString(CultureInfo.InvariantCulture) };
        if (Category is { } category)
        {
            route["category"] = category.ToString();
        }

        if (Problems)
        {
            route["problems"] = "true";
        }

        if (!string.IsNullOrWhiteSpace(Query))
        {
            route["query"] = Query;
        }

        if (From is { } from)
        {
            route["from"] = from.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        }

        if (To is { } to)
        {
            route["to"] = to.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        }

        return route;
    }
}

public sealed record ActivityListPage(ActivityFilter Filter, ActivityPage Page, DateOnly Today)
{
    public IEnumerable<IGrouping<DateOnly, ActivityItem>> Days =>
        Page.Items.GroupBy(i => DateOnly.FromDateTime(i.At.ToOffset(ActivityLabels.TurkeyOffset).DateTime));
}

/// <summary>Kayıt türlerinin Türkçe adları, rozetleri ve kaydın ilgili olduğu ekran.</summary>
public static class ActivityLabels
{
    public static readonly TimeSpan TurkeyOffset = TimeSpan.FromHours(3);

    public static string Of(ActivityCategory category) => category switch
    {
        ActivityCategory.Order => "Sipariş",
        ActivityCategory.Payment => "Ödeme",
        ActivityCategory.Catalog => "Ürün ve kategori",
        ActivityCategory.Content => "Site içeriği",
        ActivityCategory.Shipping => "Kargo ücreti",
        ActivityCategory.Customer => "Mesaj, talep, yorum",
        ActivityCategory.Email => "E-posta",
        ActivityCategory.Security => "Giriş ve güvenlik",
        ActivityCategory.System => "Sistem",
        _ => category.ToString(),
    };

    public static (string Text, string Badge)? Level(ActivityLevel level) => level switch
    {
        ActivityLevel.Warning => ("Dikkat", "badge--sun"),
        ActivityLevel.Error => ("Sorun", "badge--berry"),
        _ => null,
    };

    public static string Day(DateOnly day, DateOnly today, CultureInfo culture) =>
        day == today ? "Bugün"
        : day == today.AddDays(-1) ? "Dün"
        : day.ToString(day.Year == today.Year ? "d MMMM dddd" : "d MMMM yyyy", culture);

    /// <summary>Kaydın açıldığı admin ekranı; silinen ya da kimliği bilinmeyen kayıtta yok.</summary>
    public static (string Controller, string Action, int? Id)? Target(ActivityItem item)
    {
        ArgumentNullException.ThrowIfNull(item);
        return (item.SubjectType, item.SubjectId) switch
        {
            ("SiteProfile", _) => ("SiteContent", "Index", null),
            ("ShippingZone", _) => ("Shipping", "Index", null),
            ("ProductReview", _) => ("Reviews", "Index", null),
            ("Email", _) => ("Emails", "Index", null),
            _ when item.SubjectId is null || item.Summary.EndsWith("silindi", StringComparison.Ordinal) => null,
            ("Order", { } id) => ("Orders", "Detail", id),
            ("Product", { } id) => ("Products", "Edit", id),
            ("Category", { } id) => ("Categories", "Edit", id),
            ("FaqItem", { } id) => ("Faq", "Edit", id),
            ("HomeSlide", { } id) => ("HomeSlides", "Edit", id),
            ("ContactMessage", { } id) => ("Messages", "Detail", id),
            ("CustomRequest", { } id) => ("CustomRequests", "Detail", id),
            _ => null,
        };
    }
}
