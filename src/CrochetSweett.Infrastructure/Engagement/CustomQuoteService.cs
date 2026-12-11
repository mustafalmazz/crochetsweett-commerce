using CrochetSweett.Application.Engagement;
using CrochetSweett.Application.Shopping;
using CrochetSweett.Domain.Catalog;
using CrochetSweett.Domain.Engagement;
using CrochetSweett.Domain.Ordering;
using CrochetSweett.Infrastructure.Email;
using CrochetSweett.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace CrochetSweett.Infrastructure.Engagement;

/// <summary>
/// Teklif bağlantısıyla gelen müşteri: talebi ve teklifi görür, adresini girer, "ödeme bekleniyor" durumunda tek satırlı
/// bir sipariş açılır ve normal ödeme akışına geçilir. Fiyat formdan değil tekliften, kargo sunucudaki bölge ücretinden gelir.
/// </summary>
internal sealed class CustomQuoteService(
    AppDbContext db,
    IShippingCalculator shipping,
    CustomerPhotoUploader photos,
    AccessKeyProtector keys,
    TimeProvider time) : ICustomQuoteService
{
    private const int NumberAttempts = 3;

    public async Task<QuoteView?> GetAsync(string number, string? key, CancellationToken cancellationToken = default)
    {
        var request = await FindAsync(number, key, tracked: false, cancellationToken);
        if (request?.QuotePrice is not { } price)
        {
            return null;
        }

        string? orderNumber = null;
        string? orderKey = null;
        if (request.IsQuotePaid && request.OrderId is { } orderId)
        {
            var order = await db.Orders.AsNoTracking().Where(o => o.Id == orderId)
                .Select(o => new { o.Number, o.ProtectedAccessToken })
                .FirstOrDefaultAsync(cancellationToken);
            orderNumber = order?.Number;
            orderKey = keys.TryUnprotect(order?.ProtectedAccessToken);
        }

        return new QuoteView(
            request.Number,
            request.Name,
            request.Email,
            request.Phone,
            request.CountryCode,
            request.Description,
            request.ProductName,
            request.QuoteMessage,
            price,
            request.QuoteProductionDays ?? 0,
            [.. request.Photos.OrderBy(p => p.SortOrder).Select(photos.View)],
            request.IsQuotePaid ? QuoteState.Paid : QuoteState.Open,
            orderNumber,
            orderKey);
    }

    public async Task<QuoteTotals?> TotalsAsync(string number, string? key, string? countryCode, CancellationToken cancellationToken = default)
    {
        var request = await FindAsync(number, key, tracked: false, cancellationToken);
        if (request?.QuotePrice is not { } price)
        {
            return null;
        }

        var country = Countries.Find(countryCode?.Trim().ToUpperInvariant());
        if (country is null)
        {
            return new QuoteTotals(price, null, null, null, ShipsToCountry: true);
        }

        var fee = await shipping.QuoteAsync(country.Code, price, cancellationToken);
        return new QuoteTotals(price, country.Code, fee, fee is { } f ? price + f : null, fee is not null);
    }

    public async Task<PlaceOrderResult> PlaceOrderAsync(string number, string? key, CheckoutInput input, string culture, string lineName, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentException.ThrowIfNullOrWhiteSpace(lineName);

        var request = await FindAsync(number, key, tracked: true, cancellationToken);
        if (request?.QuotePrice is not { } price || request.IsQuotePaid)
        {
            return new PlaceOrderResult(CheckoutProblem.CartChanged);
        }

        var country = Countries.Find(input.CountryCode?.Trim().ToUpperInvariant());
        if (country is null || await shipping.QuoteAsync(country.Code, price, cancellationToken) is not { } fee)
        {
            return new PlaceOrderResult(CheckoutProblem.CountryNotShipped);
        }

        var now = time.GetUtcNow();

        // Daha önce açılıp ödenmemiş teklif siparişi: ödeme denemesi sürüyorsa onu kullan (çift ödeme olmasın),
        // yoksa iptal edip yeni adresle yenisini aç.
        if (request.OrderId is { } previousId)
        {
            var previous = await db.Orders.Include(o => o.Payments).FirstOrDefaultAsync(o => o.Id == previousId, cancellationToken);
            if (previous?.Status == OrderStatus.PendingPayment)
            {
                if (previous.Payments.Any(p => p.Status == PaymentStatus.Pending))
                {
                    var previousKey = keys.TryUnprotect(previous.ProtectedAccessToken);
                    return previousKey is null
                        ? new PlaceOrderResult(CheckoutProblem.CartChanged)
                        : new PlaceOrderResult(CheckoutProblem.None, previous.Number, previousKey);
                }

                previous.ChangeStatus(OrderStatus.Cancelled, now, "Müşteri teklifi yeni bilgilerle tekrar onayladı.");
            }
        }

        // Satır görseli: müşterinin ilham fotoğrafı, yoksa ilham alınan ürünün ilk görseli.
        var image = request.Photos.OrderBy(p => p.SortOrder).Select(p => p.PublicId).FirstOrDefault();
        if (image is null && request.ProductId is { } productId)
        {
            image = await db.Set<ProductImage>().AsNoTracking()
                .Where(i => EF.Property<int>(i, "ProductId") == productId)
                .OrderBy(i => i.SortOrder)
                .Select(i => i.PublicId)
                .FirstOrDefaultAsync(cancellationToken);
        }

        var turkish = culture == "tr";
        var line = OrderLine.Custom(lineName, request.QuoteMessage ?? string.Empty, image, price, request.QuoteProductionDays ?? 1);

        var address = new Address(
            input.FullName.Trim(),
            input.Phone.Trim(),
            input.Line1.Trim(),
            Blank(input.Line2),
            input.City.Trim(),
            Blank(input.Region),
            input.PostalCode.Trim(),
            country.Code);

        var (order, token) = Order.Place(turkish ? "tr" : "en", input.Email, address, [line], fee, input.Note, now);
        order.KeepProtectedAccessToken(keys.Protect(token));
        db.Orders.Add(order);

        for (var attempt = 1; ; attempt++)
        {
            try
            {
                await db.SaveChangesAsync(cancellationToken);
                break;
            }
            catch (DbUpdateException) when (attempt < NumberAttempts)
            {
                order.RegenerateNumber(now);
            }
        }

        // Sipariş kimliği kayıttan sonra belli olur.
        request.LinkOrder(order.Id);
        await db.SaveChangesAsync(cancellationToken);
        return new PlaceOrderResult(CheckoutProblem.None, order.Number, token);
    }

    private async Task<CustomRequest?> FindAsync(string number, string? key, bool tracked, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(number) || string.IsNullOrEmpty(key))
        {
            return null;
        }

        var normalized = number.Trim().ToUpperInvariant();
        var query = tracked ? db.CustomRequests : db.CustomRequests.AsNoTracking();
        var request = await query.FirstOrDefaultAsync(r => r.Number == normalized, cancellationToken);
        return request is not null && request.HasQuoteToken(key) ? request : null;
    }

    private static string? Blank(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
