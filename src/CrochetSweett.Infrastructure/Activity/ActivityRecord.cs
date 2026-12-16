using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Unicode;
using CrochetSweett.Application.Activity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CrochetSweett.Infrastructure.Activity;

/// <summary>İşlem kaydı satırı. Sadece eklenir; değiştirilmez, admin panelinden silinemez (saklama süresi dolunca bakım işi siler).</summary>
internal sealed class ActivityRecord
{
    public const int SummaryMaxLength = 300;
    public const int SubjectMaxLength = 200;
    public const int ActorMaxLength = 256;

    // Aramada ve veritabanında okunur kalsın diye Türkçe harfler kaçırılmaz.
    private static readonly JsonSerializerOptions Json = new() { Encoder = JavaScriptEncoder.Create(UnicodeRanges.All) };

    private ActivityRecord()
    {
    }

    public long Id { get; private set; }

    public DateTimeOffset At { get; private set; }

    public ActivityCategory Category { get; private set; }

    public ActivityLevel Level { get; private set; }

    public string Summary { get; private set; } = string.Empty;

    public string? Subject { get; private set; }

    /// <summary>Kayda bağlantı için: "Order", "Product" vb. ve kimliği (yeni eklenen kayıtta kimlik henüz bilinmez).</summary>
    public string? SubjectType { get; private set; }

    public int? SubjectId { get; private set; }

    public string Actor { get; private set; } = string.Empty;

    public string? Ip { get; private set; }

    public string? TraceId { get; private set; }

    /// <summary>ActivityChange listesi (JSON); değişiklik yoksa null.</summary>
    public string? Changes { get; private set; }

    public static ActivityRecord Create(
        DateTimeOffset at,
        IActivityActor actor,
        ActivityEntry entry,
        string? subjectType = null,
        int? subjectId = null) => new()
        {
            At = at,
            Category = entry.Category,
            Level = entry.Level,
            Summary = Cut(entry.Summary, SummaryMaxLength)!,
            Subject = Cut(entry.Subject, SubjectMaxLength),
            SubjectType = subjectType,
            SubjectId = subjectId,
            Actor = Cut(entry.Actor ?? actor.Name, ActorMaxLength)!,
            Ip = Cut(actor.Ip, 45),
            TraceId = Cut(actor.TraceId, 64),
            Changes = entry.Changes.Count == 0 ? null : JsonSerializer.Serialize(entry.Changes, Json),
        };

    public ActivityItem ToItem() => new(Id, At, Category, Level, Summary, Subject, SubjectType, SubjectId, Actor, Ip, TraceId, ReadChanges());

    private List<ActivityChange> ReadChanges()
    {
        if (Changes is null)
        {
            return [];
        }

        try
        {
            return JsonSerializer.Deserialize<List<ActivityChange>>(Changes, Json) ?? [];
        }
        catch (JsonException)
        {
            return []; // tek bozuk satır bütün listeyi düşürmesin
        }
    }

    private static string? Cut(string? value, int max) => value is null || value.Length <= max ? value : value[..(max - 1)] + "…";
}

internal sealed class ActivityRecordConfiguration : IEntityTypeConfiguration<ActivityRecord>
{
    public void Configure(EntityTypeBuilder<ActivityRecord> builder)
    {
        builder.ToTable("ActivityLog");
        builder.Property(a => a.Summary).HasMaxLength(ActivityRecord.SummaryMaxLength);
        builder.Property(a => a.Subject).HasMaxLength(ActivityRecord.SubjectMaxLength);
        builder.Property(a => a.SubjectType).HasMaxLength(40).IsUnicode(false);
        builder.Property(a => a.Actor).HasMaxLength(ActivityRecord.ActorMaxLength);
        builder.Property(a => a.Ip).HasMaxLength(45).IsUnicode(false);
        builder.Property(a => a.TraceId).HasMaxLength(64).IsUnicode(false);
        builder.HasIndex(a => a.At);
        builder.HasIndex(a => new { a.Category, a.At });
        builder.HasIndex(a => new { a.Level, a.At });
    }
}
