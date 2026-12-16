using System.Globalization;
using CrochetSweett.Application.Activity;
using CrochetSweett.Application.Pricing;
using CrochetSweett.Domain.Common;
using CrochetSweett.Infrastructure.Activity;
using CrochetSweett.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace CrochetSweett.Infrastructure.Pricing;

internal sealed partial class ExchangeRateService(
    AppDbContext db,
    IExchangeRateSource source,
    IActivityLog activity,
    TimeProvider time,
    ILogger<ExchangeRateService> logger) : IExchangeRateService
{
    /// <summary>Kaynağa bundan sık sorulmaz (TCMB günde bir yayımlar; bakım işi saatte bir çalışır).</summary>
    public static readonly TimeSpan CheckEvery = TimeSpan.FromHours(6);

    /// <summary>Bir seferde bundan büyük değişim hatalı veri sayılır, eski kur korunur.</summary>
    public const decimal MaxJump = 0.30m;

    public async Task<ExchangeRates?> CurrentAsync(CancellationToken cancellationToken = default)
    {
        var record = await db.Set<ExchangeRateRecord>().AsNoTracking().FirstOrDefaultAsync(cancellationToken);
        return record is null ? null : ToRates(record);
    }

    public async Task<ExchangeRates?> EnsureAsync(CancellationToken cancellationToken = default) =>
        await CurrentAsync(cancellationToken) ?? (await RefreshAsync(force: true, cancellationToken)).Rates;

    public async Task<RateRefresh> RefreshAsync(bool force = false, CancellationToken cancellationToken = default)
    {
        var record = await db.Set<ExchangeRateRecord>().FirstOrDefaultAsync(cancellationToken);
        var now = time.GetUtcNow();
        if (!force && record is not null && now - record.CheckedAt < CheckEvery)
        {
            return new RateRefresh(false, ToRates(record), 0, null);
        }

        ExchangeRates fetched;
        try
        {
            fetched = await source.FetchAsync(cancellationToken);
        }
#pragma warning disable CA1031 // Kur alınamadı diye bakım işi durmaz; son kurla devam edilir.
        catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
#pragma warning restore CA1031
        {
            LogFetchFailed(logger, ex);
            return await FailAsync(record, "Döviz kuru alınamadı; son kur kullanılıyor.");
        }

        if (record is not null && (Jump(record.UsdTry, fetched.UsdTry) > MaxJump || Jump(record.UsdEur, fetched.UsdEur) > MaxJump))
        {
            return await FailAsync(record, "Gelen kur bir önceki kurdan çok farklı olduğu için kullanılmadı.");
        }

        var changed = record is null || record.UsdTry != fetched.UsdTry || record.UsdEur != fetched.UsdEur;
        if (record is null)
        {
            record = new ExchangeRateRecord();
            db.Add(record);
        }

        record.UsdTry = fetched.UsdTry;
        record.UsdEur = fetched.UsdEur;
        record.RatesAt = fetched.At;
        record.CheckedAt = now;

        var repriced = 0;
        using (ActivityInterceptor.Mute())
        {
            if (changed)
            {
                repriced = await RepriceAllAsync(fetched, cancellationToken);
            }

            await db.SaveChangesAsync(cancellationToken);
        }

        if (changed)
        {
            var tr = CultureInfo.GetCultureInfo("tr-TR");
            await activity.WriteAsync(new ActivityEntry(ActivityCategory.Catalog, ActivityLevel.Info, "Döviz kuru güncellendi, TL ve euro fiyatları yeniden hesaplandı")
            {
                Changes =
                [
                    new ActivityChange("1 dolar", null, fetched.UsdTry.ToString("0.####", tr) + " TL"),
                    new ActivityChange("1 dolar", null, fetched.UsdEur.ToString("0.####", tr) + " euro"),
                    new ActivityChange("Fiyatı yenilenen ürün/kargo", null, repriced.ToString(CultureInfo.InvariantCulture)),
                ],
            });
        }

        return new RateRefresh(true, fetched, repriced, null);
    }

    private async Task<int> RepriceAllAsync(ExchangeRates rates, CancellationToken cancellationToken)
    {
        var count = 0;
        var products = await db.Products
            .Include(p => p.OptionGroups).ThenInclude(g => g.Values)
            .AsSplitQuery()
            .ToListAsync(cancellationToken);
        foreach (var product in products)
        {
            try
            {
                count += product.ApplyUsdPricing(rates) ? 1 : 0;
            }
            catch (DomainException ex)
            {
                LogRepriceFailed(logger, ex, product.Id);
            }
        }

        foreach (var zone in await db.ShippingZones.ToListAsync(cancellationToken))
        {
            count += zone.ApplyUsdPricing(rates) ? 1 : 0;
        }

        return count;
    }

    private async Task<RateRefresh> FailAsync(ExchangeRateRecord? record, string problem)
    {
        await activity.WriteAsync(new ActivityEntry(ActivityCategory.System, ActivityLevel.Warning, problem)
        {
            Subject = TcmbRateSource.Address.Host,
            QuietFor = TimeSpan.FromDays(1),
        });
        return new RateRefresh(true, record is null ? null : ToRates(record), 0, problem);
    }

    private static decimal Jump(decimal before, decimal after) => before <= 0 ? 0 : Math.Abs(after - before) / before;

    private static ExchangeRates ToRates(ExchangeRateRecord record) => new(record.UsdTry, record.UsdEur, record.RatesAt);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Döviz kuru alınamadı")]
    private static partial void LogFetchFailed(ILogger logger, Exception exception);

    [LoggerMessage(Level = LogLevel.Error, Message = "Ürün {ProductId} kurla yeniden fiyatlanamadı")]
    private static partial void LogRepriceFailed(ILogger logger, Exception exception, int productId);
}
