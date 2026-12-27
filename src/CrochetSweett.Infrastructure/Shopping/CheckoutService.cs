using CrochetSweett.Application.Common;
using CrochetSweett.Application.Images;
using CrochetSweett.Application.Pricing;
using CrochetSweett.Application.Shopping;
using CrochetSweett.Domain.Common;
using CrochetSweett.Domain.Ordering;
using CrochetSweett.Infrastructure.Catalog;
using CrochetSweett.Infrastructure.Email;
using CrochetSweett.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace CrochetSweett.Infrastructure.Shopping;

internal sealed class ShippingCalculator(AppDbContext db) : IShippingCalculator, IMarketResolver
{
    public async Task<Market> ForCountryAsync(string? countryCode, CancellationToken cancellationToken = default)
    {
        var code = Countries.Find(countryCode?.Trim().ToUpperInvariant())?.Code ?? string.Empty;
        return (await ZoneForAsync(code, cancellationToken))?.Market ?? Market.FromCurrency(Currency.USD);
    }

    public async Task<Money?> QuoteAsync(string countryCode, Money subtotal, CancellationToken cancellationToken = default)
    {
        var country = Countries.Find(countryCode?.Trim().ToUpperInvariant());
        if (country is null)
        {
            return null;
        }

        return (await ZoneForAsync(country.Code, cancellationToken))?.Quote(subtotal);
    }

    public async Task<FreeShippingProgress?> FreeShippingAsync(string countryCode, Money subtotal, CancellationToken cancellationToken = default)
    {
        var country = Countries.Find(countryCode?.Trim().ToUpperInvariant());
        if (country is null)
        {
            return null;
        }

        var rate = (await ZoneForAsync(country.Code, cancellationToken))?.RateIn(subtotal.Currency);
        if (rate?.FreeAbove is not { } limit || limit <= 0)
        {
            return null;
        }

        var remaining = Math.Max(0m, limit - subtotal.Amount);
        return new FreeShippingProgress(new Money(limit, subtotal.Currency), new Money(remaining, subtotal.Currency));
    }

    private async Task<Domain.Shopping.ShippingZone?> ZoneForAsync(string countryCode, CancellationToken cancellationToken)
    {
        // Birkaç satırlık tablo: hepsini okuyup bellekte eşlemek, virgüllü listeyi SQL'de aramaktan basit ve güvenli.
        var zones = await db.ShippingZones.AsNoTracking().OrderBy(z => z.SortOrder).ToListAsync(cancellationToken);
        return (countryCode.Length == 0 ? null : zones.FirstOrDefault(z => z.Lists(countryCode))) ?? zones.FirstOrDefault(z => z.IsRestOfWorld);
    }
}

internal sealed class CheckoutService(AppDbContext db, CartService carts, IShippingCalculator shipping, IMarketResolver markets, AccessKeyProtector keys, TimeProvider time) : ICheckoutService
{
    private const int NumberAttempts = 3;

    public async Task<CheckoutSummary> SummarizeAsync(Guid? cartId, string? countryCode, string culture, Market browsing, CancellationToken cancellationToken = default)
    {
        var country = Countries.Find(countryCode?.Trim().ToUpperInvariant());
        var market = country is null ? browsing : await markets.ForCountryAsync(country.Code, cancellationToken);
        var cart = await carts.GetAsync(cartId, culture, market, cancellationToken);
        if (cart.IsEmpty || country is null)
        {
            return new CheckoutSummary(cart, country?.Code, null, null, ShipsToCountry: true);
        }

        var fee = await shipping.QuoteAsync(country.Code, cart.Subtotal, cancellationToken);
        var free = fee is null ? null : await shipping.FreeShippingAsync(country.Code, cart.Subtotal, cancellationToken);
        return new CheckoutSummary(cart, country.Code, fee, fee is { } f ? cart.Subtotal + f : null, fee is not null) { FreeShipping = free };
    }

    public async Task<PlaceOrderResult> PlaceOrderAsync(Guid? cartId, CheckoutInput input, string culture, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);

        var country = Countries.Find(input.CountryCode?.Trim().ToUpperInvariant());
        var market = await markets.ForCountryAsync(country?.Code, cancellationToken);
        var priced = await carts.PriceAsync(cartId, culture, market, cancellationToken);
        if (priced.Count == 0)
        {
            return new PlaceOrderResult(CheckoutProblem.CartEmpty);
        }

        if (priced.Any(l => l.UnitPrice is null))
        {
            return new PlaceOrderResult(CheckoutProblem.CartChanged);
        }

        if (country is null)
        {
            return new PlaceOrderResult(CheckoutProblem.CountryNotShipped);
        }

        var turkish = CategoryCatalog.IsTurkish(culture);
        var lines = priced
            .Select(l => new OrderLine(
                l.Product.Id,
                CartService.Pick(l.Product.Name, turkish),
                string.Join(" · ", CartService.DescribeOptions(l.Product, l.Item.SelectedValueIds, turkish)),
                l.Product.Images.Count > 0 ? l.Product.Images[0].PublicId : null,
                l.UnitPrice!.Value,
                l.Item.Quantity,
                l.Product.ProductionDaysMax))
            .ToList();

        var subtotal = priced.Aggregate(Money.Zero(market.Currency), (sum, l) => sum + (l.UnitPrice!.Value * l.Item.Quantity));
        if (await shipping.QuoteAsync(country.Code, subtotal, cancellationToken) is not { } fee)
        {
            return new PlaceOrderResult(CheckoutProblem.CountryNotShipped);
        }

        // Müşteri onaylamadığı bir tutarı ödemesin: ülke değişip toplam yenilenmeden gönderildiyse önce yeni toplam gösterilir.
        if (input.SeenTotal is { } seen && !string.Equals(seen, (subtotal + fee).ToString(), StringComparison.Ordinal))
        {
            return new PlaceOrderResult(CheckoutProblem.TotalChanged);
        }

        var address = new Address(
            input.FullName.Trim(),
            input.Phone.Trim(),
            input.Line1.Trim(),
            Blank(input.Line2),
            input.City.Trim(),
            Blank(input.Region),
            input.PostalCode.Trim(),
            country.Code);

        var now = time.GetUtcNow();
        var (order, token) = Order.Place(turkish ? "tr" : "en", input.Email, address, lines, fee, input.Note, now, cartId);
        order.KeepProtectedAccessToken(keys.Protect(token));
        db.Orders.Add(order);

        // Sipariş numarası rastgele; çakışma (benzersiz index) çok düşük olasılık, olursa yeni numarayla tekrar dene.
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                await db.SaveChangesAsync(cancellationToken);
                return new PlaceOrderResult(CheckoutProblem.None, order.Number, token);
            }
            catch (DbUpdateException) when (attempt < NumberAttempts)
            {
                if (!await NumberTakenAsync(order.Number, cancellationToken))
                {
                    throw;
                }

                order.RegenerateNumber(now);
            }
        }
    }

    private Task<bool> NumberTakenAsync(string number, CancellationToken cancellationToken) =>
        db.Orders.AsNoTracking().AnyAsync(o => o.Number == number, cancellationToken);

    private static string? Blank(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}

internal sealed class OrderTracking(AppDbContext db, IImageService images) : IOrderTracking
{
    public async Task<OrderView?> FindAsync(string number, string? accessToken, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(number) || string.IsNullOrEmpty(accessToken))
        {
            return null;
        }

        var normalized = number.Trim().ToUpperInvariant();
        var order = await db.Orders.AsNoTracking().Include(o => o.Lines).FirstOrDefaultAsync(o => o.Number == normalized, cancellationToken);
        if (order is null || !order.HasAccessToken(accessToken))
        {
            return null;
        }

        return new OrderView(
            order.Number,
            order.Status,
            order.CreatedAt,
            order.Email,
            order.ShippingAddress,
            [.. order.Lines.OrderBy(l => l.Id).Select(l => new OrderLineView(
                l.ProductName,
                l.OptionsText,
                l.ImagePublicId is null ? null : images.GetUrl(l.ImagePublicId, ImageSize.Thumb),
                l.Quantity,
                new Money(l.UnitPrice, order.Currency),
                new Money(l.UnitPrice, order.Currency) * l.Quantity))],
            order.SubtotalMoney,
            order.ShippingMoney,
            order.TotalMoney,
            order.ProductionDaysMax,
            order.CustomerNote,
            order.Carrier,
            order.TrackingNumber);
    }
}

internal sealed class ShippingAdminService(AppDbContext db, IExchangeRateService exchangeRates) : IShippingAdminService
{
    private static readonly Currency[] Offered = [Currency.TRY, Currency.USD, Currency.EUR];

    public async Task<IReadOnlyList<ShippingZoneAdminView>> ListAsync(CancellationToken cancellationToken = default)
    {
        var zones = await db.ShippingZones.AsNoTracking().OrderBy(z => z.SortOrder).ToListAsync(cancellationToken);
        return [.. zones.Select(z => new ShippingZoneAdminView(
            z.Id,
            z.Name,
            z.IsRestOfWorld ? [] : z.CountryCodes.Split(','),
            [.. Offered.Select(c => z.RateIn(c) is { } r ? new ShippingRateInput(c, r.Amount, r.FreeAbove) : new ShippingRateInput(c, null, null))])
        {
            Currency = z.Currency,
            InputCurrency = z.InputCurrency,
            PricePercent = z.PricePercent,
        })];
    }

    public async Task<OperationResult> SaveRateAsync(int zoneId, decimal? amount, decimal? pricePercent = null, CancellationToken cancellationToken = default)
    {
        // Kur, değişiklikten ÖNCE alınır: ilk alımda kur servisi aynı DbContext ile (işlem kaydı susturulmuş) kaydeder.
        var current = await exchangeRates.EnsureAsync(cancellationToken);
        var zone = await db.ShippingZones.FirstOrDefaultAsync(z => z.Id == zoneId, cancellationToken);
        if (zone is null)
        {
            return OperationResult.NotFound();
        }

        // Satıcı tek para biriminde girer; diğer ücretler (ve ücretsiz kargo sınırları) kurla hesaplanır.
        if (amount is not { } fee)
        {
            return OperationResult.Fail("Amount_USD", $"Kargo ücretini {(zone.InputCurrency == Currency.TRY ? "TL" : "dolar")} olarak girin (ücretsizse 0).");
        }

        try
        {
            zone.SetRate(zone.InputCurrency, fee, zone.RateIn(zone.InputCurrency)?.FreeAbove);
            if (pricePercent is { } percent)
            {
                zone.SetPricePercent(percent);
            }
        }
        catch (Exception ex) when (ex is DomainException or ArgumentException)
        {
            return OperationResult.Fail("Amount_USD", ex.Message);
        }

        if (current is not null)
        {
            zone.ApplyUsdPricing(current);
        }
        else if (Offered.Any(c => zone.RateIn(c) is null))
        {
            return OperationResult.Fail("Amount_USD", "Döviz kuru şu an alınamadı; diğer para birimlerindeki ücretler hesaplanamadı. Biraz sonra tekrar kaydedin.");
        }

        db.Entry(zone).Property(z => z.UpdatedAt).IsModified = true;
        await db.SaveChangesAsync(cancellationToken);
        return OperationResult.Success(zone.Id);
    }

    public async Task<OperationResult> SaveFreeLimitsAsync(IReadOnlyDictionary<int, decimal?> limits, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(limits);

        var current = await exchangeRates.EnsureAsync(cancellationToken);
        var zones = await db.ShippingZones.Where(z => limits.Keys.Contains(z.Id)).ToListAsync(cancellationToken);
        if (zones.Count != limits.Count)
        {
            return OperationResult.NotFound();
        }

        foreach (var zone in zones)
        {
            var limit = limits[zone.Id];
            var key = zone.Id.ToString(System.Globalization.CultureInfo.InvariantCulture);
            if (limit is null)
            {
                // Sınırı kaldırmak için kur gerekmez.
                foreach (var rate in zone.Rates.ToList())
                {
                    zone.SetRate(rate.Currency, rate.Amount, null);
                }

                continue;
            }

            if (zone.RateIn(zone.InputCurrency) is not { } own)
            {
                return OperationResult.Fail(key, "Önce bu bölgenin kargo ücretini girin.");
            }

            if (current is null)
            {
                return OperationResult.Fail(key, "Döviz kuru şu an alınamadı; diğer para birimlerindeki sınırlar hesaplanamadı. Biraz sonra tekrar kaydedin.");
            }

            try
            {
                zone.SetRate(zone.InputCurrency, own.Amount, limit);
            }
            catch (Exception ex) when (ex is DomainException or ArgumentException)
            {
                return OperationResult.Fail(key, ex.Message);
            }

            zone.ApplyUsdPricing(current);
        }

        await db.SaveChangesAsync(cancellationToken);
        return OperationResult.Success(0);
    }
}
