using CrochetSweett.Application.Activity;
using CrochetSweett.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace CrochetSweett.IntegrationTests.Infrastructure;

/// <summary>İşlem kayıtlarını testlerden okumak için yardımcılar (kayıt servisi tekildir; doğrudan siteden alınır).</summary>
internal static class ActivityProbe
{
    public static IActivityLog LogOf(SiteFactory factory)
    {
        ArgumentNullException.ThrowIfNull(factory);
        return factory.Services.GetRequiredService<IActivityLog>();
    }

    /// <summary>Ölçüte uyan tüm kayıtlar (sayfa sayfa okunur), en yeniden eskiye.</summary>
    public static async Task<List<ActivityItem>> FindAsync(SiteFactory factory, string? text = null, ActivityCategory? category = null)
    {
        var log = LogOf(factory);
        var items = new List<ActivityItem>();
        for (var page = 1; ; page++)
        {
            var result = await log.SearchAsync(new ActivityQuery(category, false, text, null, null, page));
            items.AddRange(result.Items);
            if (!result.HasNext)
            {
                return items;
            }
        }
    }

    /// <summary>Şu ana kadarki en büyük kayıt numarası; sonradan yazılanları ayırmak için.</summary>
    public static async Task<long> LastIdAsync(SiteFactory factory)
    {
        var page = await LogOf(factory).SearchAsync(new ActivityQuery(null, false, null, null, null, 1));
        return page.Items.Count == 0 ? 0 : page.Items.Max(i => i.Id);
    }

    /// <summary>Verilen numaradan sonra yazılan kayıtlar, yazılma sırasıyla.</summary>
    public static async Task<List<ActivityItem>> AfterAsync(SiteFactory factory, long afterId, string? text = null) =>
        [.. (await FindAsync(factory, text)).Where(i => i.Id > afterId).OrderBy(i => i.Id)];

    /// <summary>Konusu verilen kayıtların zamanını değiştirir (saklama süresi ve tarih filtresi testleri için).</summary>
    public static async Task SetTimeAsync(SiteFactory factory, string subject, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(factory);
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var rows = await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE ActivityLog SET [At] = {at} WHERE Subject = {subject}");
        Assert.True(rows >= 1, "Zamanı değiştirilecek kayıt bulunamadı.");
    }

    /// <summary>Kaydın görünen bütün alanları tek metinde (kişisel veri sızıntısı denetimi için). Takip no rastgele onaltılık olduğundan dahil değildir.</summary>
    public static string Flatten(ActivityItem item)
    {
        ArgumentNullException.ThrowIfNull(item);
        return string.Join(
            '\n',
            new[] { item.Summary, item.Subject, item.SubjectType, item.Actor, item.Ip }
                .Concat(item.Changes.SelectMany(c => new[] { c.Field, c.Old, c.New }))
                .Where(s => s is not null));
    }
}
