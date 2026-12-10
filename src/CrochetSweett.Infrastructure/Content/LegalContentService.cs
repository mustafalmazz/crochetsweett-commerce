using CrochetSweett.Application.Common;
using CrochetSweett.Application.Content;
using CrochetSweett.Domain.Common;
using CrochetSweett.Domain.Content;
using CrochetSweett.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace CrochetSweett.Infrastructure.Content;

internal sealed class LegalContentService(AppDbContext db) : ILegalContentService
{
    public async Task<IReadOnlyList<LegalDocumentView>> ListAsync(CancellationToken cancellationToken = default)
    {
        var documents = await db.LegalDocuments.ToListAsync(cancellationToken);
        return [.. Enum.GetValues<LegalDocumentKind>().Select(kind => View(kind, documents.FirstOrDefault(d => d.Kind == kind)))];
    }

    public async Task<LegalDocumentView> GetAsync(LegalDocumentKind kind, CancellationToken cancellationToken = default) =>
        View(kind, await db.LegalDocuments.FirstOrDefaultAsync(d => d.Kind == kind, cancellationToken));

    public async Task<OperationResult> SaveAsync(LegalDocumentKind kind, string? bodyTr, string? bodyEn, string? version, CancellationToken cancellationToken = default)
    {
        if (!Enum.IsDefined(kind))
        {
            return OperationResult.NotFound();
        }

        var document = await db.LegalDocuments.FirstOrDefaultAsync(d => d.Kind == kind, cancellationToken);
        if (document is null)
        {
            // İlk kayıt: formda sürüm yok. Bu arada başkası oluşturduysa benzersiz index çakışma olarak döner.
            document = LegalDocument.Create(kind);
            db.LegalDocuments.Add(document);
        }
        else if (!RowVersions.TryExpect(db.Entry(document), version))
        {
            return OperationResult.Conflict();
        }

        try
        {
            document.Update(bodyTr, bodyEn);
        }
        catch (DomainException ex)
        {
            return OperationResult.Fail(ex.Message);
        }

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException)
        {
            return OperationResult.Conflict();
        }

        return OperationResult.Success(document.Id);
    }

    private LegalDocumentView View(LegalDocumentKind kind, LegalDocument? document) =>
        document is null
            ? new LegalDocumentView(kind, string.Empty, string.Empty, null, string.Empty)
            : new LegalDocumentView(kind, document.BodyTr, document.BodyEn, document.UpdatedAt, RowVersions.Encode(db.Entry(document)));
}
