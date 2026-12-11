using CrochetSweett.Application.Images;
using CrochetSweett.Application.Notifications;
using CrochetSweett.Domain.Common;
using CrochetSweett.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace CrochetSweett.Infrastructure.Email;

internal sealed class NotificationData(AppDbContext db, IImageService images, AccessKeyProtector keys) : INotificationData
{
    public async Task<OrderEmailData?> OrderAsync(int id, CancellationToken cancellationToken = default)
    {
        var order = await db.Orders.AsNoTracking().Include(o => o.Lines).FirstOrDefaultAsync(o => o.Id == id, cancellationToken);
        if (order is null)
        {
            return null;
        }

        var lines = order.Lines
            .OrderBy(l => l.Id)
            .Select(l => new OrderEmailLine(
                l.ProductName,
                l.OptionsText,
                l.ImagePublicId is null ? null : images.GetUrl(l.ImagePublicId, ImageSize.Thumb),
                l.Quantity,
                new Money(l.UnitPrice, order.Currency) * l.Quantity))
            .ToList();

        return new OrderEmailData(
            order.Id, order.Number, order.Status, order.Culture, order.Email,
            keys.TryUnprotect(order.ProtectedAccessToken),
            order.ShippingAddress, lines, order.SubtotalMoney, order.ShippingMoney, order.TotalMoney,
            order.ProductionDaysMax, order.CustomerNote, order.Carrier, order.TrackingNumber, order.CreatedAt);
    }

    public Task<MessageEmailData?> MessageAsync(int id, CancellationToken cancellationToken = default) =>
        db.ContactMessages.AsNoTracking()
            .Where(m => m.Id == id)
            .Select(m => new MessageEmailData(m.Id, m.Name, m.Email, m.OrderNumber, m.Message, m.Culture, m.CreatedAt))
            .FirstOrDefaultAsync(cancellationToken);

    public async Task<CustomRequestEmailData?> CustomRequestAsync(int id, CancellationToken cancellationToken = default)
    {
        var r = await db.CustomRequests.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
        return r is null
            ? null
            : new CustomRequestEmailData(
                r.Id, r.Number, r.Name, r.Email, r.Phone, r.CountryCode, r.Culture, r.ProductName, r.Description,
                r.Colors, r.Size, r.Budget, r.NeededBy, r.Photos.Count,
                r.QuotePrice, r.QuoteProductionDays, r.QuoteMessage, keys.TryUnprotect(r.ProtectedQuoteToken), r.CreatedAt);
    }

    public async Task<ReviewEmailData?> ReviewAsync(int id, CancellationToken cancellationToken = default)
    {
        var review = await db.ProductReviews.AsNoTracking().FirstOrDefaultAsync(r => r.Id == id, cancellationToken);
        if (review is null)
        {
            return null;
        }

        var product = await db.Products.AsNoTracking().Where(p => p.Id == review.ProductId).Select(p => p.Name.Tr).FirstOrDefaultAsync(cancellationToken);
        var order = await db.Orders.AsNoTracking().Where(o => o.Id == review.OrderId).Select(o => o.Number).FirstOrDefaultAsync(cancellationToken);
        return new ReviewEmailData(review.Id, product ?? "(silinmiş ürün)", order ?? string.Empty, review.Rating, review.AuthorName, review.Body, review.Photos.Count);
    }
}
