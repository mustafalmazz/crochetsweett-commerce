using CrochetSweett.Application.Common;
using CrochetSweett.Domain.Content;

namespace CrochetSweett.Application.Content;

/// <summary>Yasal metinler: vitrinde okunur, admin'de düzenlenir.</summary>
public interface ILegalContentService
{
    /// <summary>Beş türün hepsi, kaydı olmayanlar boş metinle.</summary>
    Task<IReadOnlyList<LegalDocumentView>> ListAsync(CancellationToken cancellationToken = default);

    Task<LegalDocumentView> GetAsync(LegalDocumentKind kind, CancellationToken cancellationToken = default);

    /// <summary>Version: formdaki eşzamanlılık belirteci (ilk kayıtta boş).</summary>
    Task<OperationResult> SaveAsync(LegalDocumentKind kind, string? bodyTr, string? bodyEn, string? version, CancellationToken cancellationToken = default);
}

/// <summary>UpdatedAt kayıt yoksa null. Version ilk kayıttan önce boştur.</summary>
public sealed record LegalDocumentView(LegalDocumentKind Kind, string BodyTr, string BodyEn, DateTimeOffset? UpdatedAt, string Version)
{
    public bool IsComplete => BodyTr.Length > 0 && BodyEn.Length > 0;

    public string BodyIn(bool turkish) => turkish ? BodyTr : BodyEn;
}
