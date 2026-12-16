using System.Globalization;
using CrochetSweett.Application.Activity;
using CrochetSweett.Application.Maintenance;
using CrochetSweett.Application.Payments;
using CrochetSweett.Application.Pricing;
using CrochetSweett.Application.Shopping;
using CrochetSweett.Domain.Ordering;
using CrochetSweett.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace CrochetSweett.Infrastructure.Maintenance;

/// <summary>
/// Sıra önemli: önce bekleyen ödemeler sağlayıcıya sorulur (sonradan onaylanan bir ödeme iptal edilmesin), sonra
/// ödenmemiş eski siparişler iptal edilir, en son terk edilmiş sepetler ve süresi dolan işlem kayıtları silinir.
/// </summary>
internal sealed partial class MaintenanceService(
    AppDbContext db,
    IPaymentService payments,
    ICartService carts,
    IActivityLog activity,
    IExchangeRateService exchangeRates,
    TimeProvider time,
    ILogger<MaintenanceService> logger) : IMaintenanceService
{
    /// <summary>Sepet çerezinin ömrüyle aynı: bu süre dokunulmayan sepet zaten müşteriye ulaşamaz.</summary>
    public static readonly TimeSpan CartRetention = TimeSpan.FromDays(30);

    /// <summary>Bu süre ödenmeyen sipariş iptal edilir (müşteri sipariş sayfasından o zamana kadar tekrar ödeyebilir).</summary>
    public static readonly TimeSpan UnpaidOrderLifetime = TimeSpan.FromDays(3);

    /// <summary>İşlem kayıtlarının saklanma süresi. KVKK aydınlatma metninde de yazar; değişirse orada da değişmeli.</summary>
    public static readonly TimeSpan ActivityRetention = TimeSpan.FromDays(365);

    private const int CancelBatch = 200;

    public async Task<MaintenanceReport> RunAsync(CancellationToken cancellationToken = default)
    {
        // Kur değiştiyse TL/euro fiyatları yenilenir; alınamazsa son kurla devam edilir (kendi kaydını yazar).
        await exchangeRates.RefreshAsync(cancellationToken: cancellationToken);
        var reconciliation = await payments.ReconcilePendingAsync(cancellationToken);
        var cancelled = await CancelUnpaidOrdersAsync(cancellationToken);
        var cartsDeleted = await carts.PurgeAbandonedAsync(time.GetUtcNow() - CartRetention, cancellationToken);

        var recordsDeleted = await activity.PurgeAsync(time.GetUtcNow() - ActivityRetention, cancellationToken);

        var report = new MaintenanceReport(cartsDeleted, reconciliation.Confirmed, reconciliation.Failed, reconciliation.Unresolved, cancelled);
        LogReport(logger, report.CartsDeleted, report.PaymentsConfirmed, report.PaymentsFailed, report.PaymentsUnresolved, report.OrdersCancelled);
        await NoteRunAsync(report, recordsDeleted);
        return report;
    }

    /// <summary>İş yapıldıysa her seferinde, yapılmadıysa günde bir yazılır: satıcı cron'un çalıştığını buradan görür.</summary>
    private Task NoteRunAsync(MaintenanceReport report, int recordsDeleted)
    {
        (string Field, int Count)[] counts =
        [
            ("Onaylanan ödeme", report.PaymentsConfirmed),
            ("Başarısız sayılan ödeme", report.PaymentsFailed),
            ("Sonucu belirsiz ödeme", report.PaymentsUnresolved),
            ("İptal edilen ödenmemiş sipariş", report.OrdersCancelled),
            ("Silinen eski sepet", report.CartsDeleted),
            ("Silinen eski kayıt", recordsDeleted),
        ];
        var changes = counts
            .Where(c => c.Count > 0)
            .Select(c => new ActivityChange(c.Field, null, c.Count.ToString(CultureInfo.InvariantCulture)))
            .ToList();
        var idle = changes.Count == 0;
        return activity.WriteAsync(new ActivityEntry(ActivityCategory.System, ActivityLevel.Info, idle ? "Bakım işi çalışıyor, yapılacak bir şey yoktu" : "Bakım işi çalıştı")
        {
            Changes = changes,
            QuietFor = idle ? TimeSpan.FromDays(1) : null,
        });
    }

    private async Task<int> CancelUnpaidOrdersAsync(CancellationToken cancellationToken)
    {
        var now = time.GetUtcNow();
        var placedBefore = now - UnpaidOrderLifetime;

        // Sonucu belli olmayan (bekleyen) ödeme denemesi olan sipariş iptal edilmez: para çekilmiş olabilir.
        db.ChangeTracker.Clear();
        var orders = await db.Orders
            .Where(o => o.Status == OrderStatus.PendingPayment
                && o.CreatedAt < placedBefore
                && !o.Payments.Any(p => p.Status == PaymentStatus.Pending))
            .OrderBy(o => o.CreatedAt)
            .Take(CancelBatch)
            .ToListAsync(cancellationToken);

        var cancelled = 0;
        foreach (var order in orders)
        {
            order.ChangeStatus(OrderStatus.Cancelled, now, "Ödeme yapılmadığı için otomatik iptal edildi.");
            try
            {
                await db.SaveChangesAsync(cancellationToken);
                cancelled++;
            }
            catch (DbUpdateConcurrencyException)
            {
                // Bu arada değişti (ör. müşteri tam şimdi ödedi): bu sefer atla.
                db.Entry(order).State = EntityState.Detached;
            }
        }

        return cancelled;
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Bakım: {CartsDeleted} sepet silindi, {Confirmed} ödeme onaylandı, {Failed} ödeme başarısız, {Unresolved} ödeme belirsiz, {Cancelled} sipariş iptal edildi.")]
    private static partial void LogReport(ILogger logger, int cartsDeleted, int confirmed, int failed, int unresolved, int cancelled);
}
