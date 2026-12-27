using CrochetSweett.Application.Content;
using CrochetSweett.Application.Maintenance;
using CrochetSweett.Application.Notifications;
using CrochetSweett.Application.Payments;
using CrochetSweett.Domain.Catalog;
using CrochetSweett.Domain.Content;
using CrochetSweett.Infrastructure.Images;
using CrochetSweett.Infrastructure.Payments;
using CrochetSweett.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace CrochetSweett.Infrastructure.Maintenance;

internal sealed class SiteReadiness(
    AppDbContext db,
    IPaymentGateway gateway,
    IOptions<IyzicoOptions> iyzico,
    IOptions<ImageOptions> images,
    ILegalContentService legal,
    IEmailSender email) : ISiteReadiness
{
    public async Task<ReadinessReport> CheckAsync(CancellationToken cancellationToken = default)
    {
        var legalDocuments = await legal.ListAsync(cancellationToken);

        // Bölgeler migration'da yer tutucu ücretlerle oluşturuldu (CreatedAt = UpdatedAt); satıcı bir kez kaydedince güncellenir.
        var zones = await db.ShippingZones.AsNoTracking().OrderBy(z => z.SortOrder).ToListAsync(cancellationToken);
        var unedited = zones.Where(z => z.UpdatedAt <= z.CreatedAt).Select(z => z.Name).ToList();

        var published = await db.Products.CountAsync(p => p.Status == ProductStatus.Published, cancellationToken);
        var profile = await db.SiteProfiles.AsNoTracking().FirstOrDefaultAsync(cancellationToken);

        return new ReadinessReport(
            gateway.IsConfigured,
            !iyzico.Value.BaseUrl.Contains("sandbox", StringComparison.OrdinalIgnoreCase),
            images.Value.CloudinaryConfigured,
            [.. legalDocuments.Where(d => !d.IsComplete).Select(d => d.Kind)],
            unedited,
            published)
        {
            HasAbout = profile?.HasAbout ?? false,
            HasContact = profile is not null && (profile.WhatsAppNumber is not null || profile.ContactEmail is not null),
            MissingBusiness =
            [
                .. LegalMarks.Missing(legalDocuments.SelectMany(d => new[] { d.BodyTr, d.BodyEn }), profile?.Business ?? BusinessInfo.Empty, profile?.ContactEmail),
                .. profile?.Business.KepAddress is null ? ["KEP adresi"] : Array.Empty<string>(),
            ],
            EmailLive = email.IsLive,
            HasSellerEmail = !string.IsNullOrWhiteSpace(await email.SellerAddressAsync(cancellationToken)),
        };
    }
}
