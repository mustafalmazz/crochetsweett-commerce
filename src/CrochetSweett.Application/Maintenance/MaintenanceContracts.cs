namespace CrochetSweett.Application.Maintenance;

/// <summary>
/// Hosting'in cron'u ile düzenli çağrılan bakım işi (sürekli çalışan arka plan servisi yok). Tekrar tekrar çalıştırmak güvenlidir.
/// </summary>
public interface IMaintenanceService
{
    Task<MaintenanceReport> RunAsync(CancellationToken cancellationToken = default);
}

/// <param name="CartsDeleted">Uzun süredir dokunulmamış, silinen sepetler.</param>
/// <param name="PaymentsConfirmed">Sağlayıcıya sorularak sonradan onaylanan ödemeler.</param>
/// <param name="PaymentsFailed">Sonuçlanmamış ve başarısız sayılan ödeme denemeleri.</param>
/// <param name="PaymentsUnresolved">Sonucu hâlâ kesin olmayanlar (inceleme, sağlayıcıya ulaşılamadı); sonraki çalıştırmada tekrar sorulur.</param>
/// <param name="OrdersCancelled">Ödemesi yapılmadığı için otomatik iptal edilen siparişler.</param>
public sealed record MaintenanceReport(int CartsDeleted, int PaymentsConfirmed, int PaymentsFailed, int PaymentsUnresolved, int OrdersCancelled);
