using CrochetSweett.Domain.Common;

namespace CrochetSweett.Domain.Content;

/// <summary>Sitede yayımlanan yasal metinler. Her türden tek kayıt; metni satıcı (avukat/mali müşavir onaylı) admin'den girer.</summary>
public enum LegalDocumentKind
{
    PreInformation = 1,
    DistanceSales = 2,
    Returns = 3,
    Privacy = 4,
    Cookies = 5,
}

/// <summary>
/// Yasal metin (TR + EN). Biçim düz metindir, HTML kabul edilmez: boş satır paragraf ayırır, "# " ve "## " ile başlayan satır başlık,
/// "- " ile başlayan satırlar madde listesidir.
/// </summary>
public sealed class LegalDocument : Entity, IAuditable
{
    public const int BodyMaxLength = 100_000;

    private LegalDocument()
    {
        BodyTr = string.Empty;
        BodyEn = string.Empty;
    }

    public LegalDocumentKind Kind { get; private set; }

    public string BodyTr { get; private set; }

    public string BodyEn { get; private set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }

    public bool IsComplete => BodyTr.Length > 0 && BodyEn.Length > 0;

    public static LegalDocument Create(LegalDocumentKind kind)
    {
        if (!Enum.IsDefined(kind))
        {
            throw new DomainException("Bilinmeyen yasal metin türü.");
        }

        return new LegalDocument { Kind = kind };
    }

    public void Update(string? bodyTr, string? bodyEn)
    {
        var tr = Normalize(bodyTr);
        var en = Normalize(bodyEn);
        if (tr.Length > BodyMaxLength || en.Length > BodyMaxLength)
        {
            throw new DomainException($"Metin en fazla {BodyMaxLength:N0} karakter olabilir.");
        }

        BodyTr = tr;
        BodyEn = en;
    }

    public string BodyIn(bool turkish) => turkish ? BodyTr : BodyEn;

    private static string Normalize(string? body) =>
        string.IsNullOrWhiteSpace(body) ? string.Empty : body.Replace("\r\n", "\n", StringComparison.Ordinal).Trim();
}
