using CrochetSweett.Application.Catalog;
using CrochetSweett.Application.Common;
using CrochetSweett.Application.Content;
using CrochetSweett.Application.Images;
using CrochetSweett.Domain.Common;
using CrochetSweett.Domain.Content;
using CrochetSweett.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;

namespace CrochetSweett.Infrastructure.Content;

internal sealed partial class SiteContentService(
    AppDbContext db,
    IImageService images,
    IMemoryCache cache,
    ILogger<SiteContentService> logger) : ISiteContentService
{
    private const string InfoCacheKey = "site-info";
    private static readonly TimeSpan CacheFor = TimeSpan.FromMinutes(10);

    // ---- Vitrin

    public async Task<SiteInfo> GetSiteInfoAsync(CancellationToken cancellationToken = default)
    {
        if (cache.TryGetValue(InfoCacheKey, out SiteInfo? cached) && cached is not null)
        {
            return cached;
        }

        var profile = await db.SiteProfiles.AsNoTracking().FirstOrDefaultAsync(cancellationToken);
        var hasFaq = await db.FaqItems.AnyAsync(cancellationToken);
        var info = profile is null
            ? SiteInfo.Empty with { HasFaq = hasFaq }
            : new SiteInfo(profile.HasAbout, hasFaq, profile.WhatsAppNumber, profile.ContactEmail, profile.InstagramHandle) { Business = profile.Business };
        cache.Set(InfoCacheKey, info, CacheFor);
        return info;
    }

    public async Task<AboutPageView?> GetAboutAsync(string culture, CancellationToken cancellationToken = default)
    {
        var profile = await db.SiteProfiles.AsNoTracking().FirstOrDefaultAsync(cancellationToken);
        if (profile is null || !profile.HasAbout)
        {
            return null;
        }

        var turkish = IsTurkish(culture);
        return new AboutPageView(
            turkish ? profile.AboutTr : profile.AboutEn,
            profile.AboutImagePublicId is null ? null : images.GetUrl(profile.AboutImagePublicId, ImageSize.Detail),
            profile.AboutImageWidth,
            profile.AboutImageHeight)
        {
            FocusX = profile.AboutFocusX,
            FocusY = profile.AboutFocusY,
        };
    }

    public async Task<IReadOnlyList<FaqEntry>> ListFaqAsync(string culture, CancellationToken cancellationToken = default)
    {
        var turkish = IsTurkish(culture);
        var items = await db.FaqItems.AsNoTracking().OrderBy(f => f.SortOrder).ThenBy(f => f.Id).ToListAsync(cancellationToken);
        return [.. items.Select(f => new FaqEntry(f.Id, turkish ? f.Question.Tr : f.Question.En, turkish ? f.Answer.Tr : f.Answer.En))];
    }

    // ---- Admin: künye

    public async Task<SiteProfileAdminView> GetProfileAsync(CancellationToken cancellationToken = default)
    {
        var profile = await db.SiteProfiles.FirstOrDefaultAsync(cancellationToken);
        return profile is null
            ? new SiteProfileAdminView(string.Empty, string.Empty, null, null, null, null, null, string.Empty)
            : new SiteProfileAdminView(
                profile.AboutTr,
                profile.AboutEn,
                profile.AboutImagePublicId is null ? null : images.GetUrl(profile.AboutImagePublicId, ImageSize.Detail),
                profile.WhatsAppNumber,
                profile.ContactEmail,
                profile.InstagramHandle,
                profile.UpdatedAt,
                RowVersions.Encode(db.Entry(profile)))
            {
                AboutFocusX = profile.AboutFocusX,
                AboutFocusY = profile.AboutFocusY,
                Business = profile.Business,
            };
    }

    public Task<OperationResult> SaveAboutAsync(string? aboutTr, string? aboutEn, string? version, CancellationToken cancellationToken = default) =>
        MutateProfileAsync(version, p => p.UpdateAbout(aboutTr, aboutEn), cancellationToken);

    public Task<OperationResult> SaveContactAsync(string? whatsApp, string? email, string? instagram, string? version, CancellationToken cancellationToken = default) =>
        MutateProfileAsync(version, p => p.UpdateContact(whatsApp, email, instagram), cancellationToken);

    public Task<OperationResult> SaveBusinessAsync(BusinessInfo business, string? version, CancellationToken cancellationToken = default) =>
        MutateProfileAsync(version, p => p.UpdateBusiness(business), cancellationToken);

    public Task<OperationResult> SetAboutImageAsync(Stream content, string fileName, string? version, CancellationToken cancellationToken = default) =>
        SetAboutImageAsync(content, fileName, version, 50, 50, cancellationToken);

    public async Task<OperationResult> SetAboutImageAsync(Stream content, string fileName, string? version, int focusX, int focusY, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(content);

        UploadedImage uploaded;
        try
        {
            await using var buffer = new MemoryStream();
            await content.CopyToAsync(buffer, cancellationToken);
            buffer.Position = 0;
            uploaded = await images.UploadAsync(buffer, fileName, cancellationToken);
        }
        catch (InvalidImageException ex)
        {
            return OperationResult.Fail("Image", ex.Message);
        }

        string? previous = null;
        var result = await MutateProfileAsync(
            version,
            p =>
            {
                previous = p.SetAboutImage(uploaded.PublicId, uploaded.Width, uploaded.Height);
                p.SetAboutFocus(focusX, focusY);
            },
            cancellationToken);
        await TryDeleteAsync(result.Succeeded ? previous : uploaded.PublicId);
        return result;
    }

    public async Task<OperationResult> RemoveAboutImageAsync(string? version, CancellationToken cancellationToken = default)
    {
        string? previous = null;
        var result = await MutateProfileAsync(version, p => previous = p.SetAboutImage(null, 0, 0), cancellationToken);
        if (result.Succeeded)
        {
            await TryDeleteAsync(previous);
        }

        return result;
    }

    public Task<OperationResult> SetAboutFocusAsync(int x, int y, string? version, CancellationToken cancellationToken = default) =>
        MutateProfileAsync(version, p => p.SetAboutFocus(x, y), cancellationToken);

    // ---- Admin: SSS

    public async Task<IReadOnlyList<FaqAdminItem>> ListFaqForAdminAsync(CancellationToken cancellationToken = default)
    {
        var items = await db.FaqItems.AsNoTracking().OrderBy(f => f.SortOrder).ThenBy(f => f.Id).ToListAsync(cancellationToken);
        return [.. items.Select(ToAdmin)];
    }

    public async Task<FaqAdminItem?> GetFaqAsync(int id, CancellationToken cancellationToken = default)
    {
        var item = await db.FaqItems.AsNoTracking().FirstOrDefaultAsync(f => f.Id == id, cancellationToken);
        return item is null ? null : ToAdmin(item);
    }

    public async Task<OperationResult> SaveFaqAsync(int? id, FaqInput input, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);

        var question = new LocalizedText(input.QuestionEn, input.QuestionTr);
        var answer = new LocalizedText(input.AnswerEn, input.AnswerTr);
        FaqItem? item;
        try
        {
            if (id is { } existingId)
            {
                item = await db.FaqItems.FirstOrDefaultAsync(f => f.Id == existingId, cancellationToken);
                if (item is null)
                {
                    return OperationResult.NotFound();
                }

                item.Update(question, answer, input.SortOrder ?? item.SortOrder);
            }
            else
            {
                var sortOrder = input.SortOrder ?? (await db.FaqItems.MaxAsync(f => (int?)f.SortOrder, cancellationToken) ?? -1) + 1;
                item = FaqItem.Create(question, answer, sortOrder);
                db.FaqItems.Add(item);
            }
        }
        catch (DomainException ex)
        {
            return OperationResult.Fail(ex.Message);
        }

        await db.SaveChangesAsync(cancellationToken);
        cache.Remove(InfoCacheKey);
        return OperationResult.Success(item.Id);
    }

    public async Task<OperationResult> DeleteFaqAsync(int id, CancellationToken cancellationToken = default)
    {
        // ExecuteDelete değil: silme, işlem kaydına (ActivityLog) girsin.
        var item = await db.FaqItems.FirstOrDefaultAsync(f => f.Id == id, cancellationToken);
        if (item is null)
        {
            return OperationResult.NotFound();
        }

        db.FaqItems.Remove(item);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            return OperationResult.NotFound(); // bu arada başka biri sildi
        }

        cache.Remove(InfoCacheKey);
        return OperationResult.Success(id);
    }

    public async Task<OperationResult> MoveFaqAsync(int id, MoveDirection direction, CancellationToken cancellationToken = default)
    {
        var all = await db.FaqItems.OrderBy(f => f.SortOrder).ThenBy(f => f.Id).ToListAsync(cancellationToken);
        if (!SortOrdering.Move(all, f => f.Id == id, direction, f => f.SortOrder, (f, order) => f.SetSortOrder(order)))
        {
            return OperationResult.NotFound();
        }

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            return OperationResult.Conflict();
        }

        cache.Remove(InfoCacheKey);
        return OperationResult.Success(id);
    }

    // ---- Yardımcılar

    private async Task<OperationResult> MutateProfileAsync(string? version, Action<SiteProfile> change, CancellationToken cancellationToken)
    {
        var profile = await db.SiteProfiles.FirstOrDefaultAsync(cancellationToken);
        if (profile is null)
        {
            // İlk kayıt: sürüm yok. Aynı anda iki ilk kayıt çok düşük olasılık; olursa ikinci bir satır oluşur, okuma ilkini alır.
            profile = SiteProfile.Create();
            db.SiteProfiles.Add(profile);
        }
        else if (!RowVersions.TryExpect(db.Entry(profile), version))
        {
            return OperationResult.Conflict();
        }

        try
        {
            change(profile);
        }
        catch (DomainException ex)
        {
            db.ChangeTracker.Clear();
            return OperationResult.Fail(ex.Message);
        }

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            return OperationResult.Conflict();
        }

        cache.Remove(InfoCacheKey);
        return OperationResult.Success(profile.Id);
    }

    private async Task TryDeleteAsync(string? publicId)
    {
        if (publicId is null)
        {
            return;
        }

        try
        {
            await images.DeleteAsync(publicId, CancellationToken.None);
        }
#pragma warning disable CA1031 // Depo temizliği ana işlemin sonucunu bozmamalı.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            LogImageDeleteFailed(ex, publicId);
        }
    }

    private static FaqAdminItem ToAdmin(FaqItem f) => new(f.Id, f.Question.Tr, f.Question.En, f.Answer.Tr, f.Answer.En, f.SortOrder);

    private static bool IsTurkish(string culture) => culture.StartsWith("tr", StringComparison.OrdinalIgnoreCase);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Görsel depodan silinemedi: {PublicId}")]
    private partial void LogImageDeleteFailed(Exception exception, string publicId);
}
