using CrochetSweett.Application.Common;
using CrochetSweett.Domain.Common;
using CrochetSweett.Domain.Ordering;

namespace CrochetSweett.Application.Ordering;

/// <summary>Admin: siparişleri listeler, gösterir ve durumunu ilerletir. Durum kuralları domain'dedir.</summary>
public interface IOrderAdminService
{
    Task<IReadOnlyList<OrderListItem>> ListAsync(OrderFilter filter, CancellationToken cancellationToken = default);

    /// <summary>Panel ve menü rozetleri için sayılar.</summary>
    Task<OrderCounts> CountsAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Panel satış özeti (Türkiye saatiyle): bu ay / geçen ay ciro (para birimi başına, kur dönüşümü yok) ve sipariş sayısı,
    /// son 30 günün günlük sipariş sayısı, son 30 günde en çok satan ürünler. Ödenmiş siparişler sayılır (iptal/iade hariç).
    /// </summary>
    Task<SalesSummary> SalesSummaryAsync(CancellationToken cancellationToken = default);

    Task<OrderAdminDetail?> GetAsync(int id, CancellationToken cancellationToken = default);

    Task<OperationResult> ChangeStatusAsync(int id, OrderStatus target, string? note, string? version, CancellationToken cancellationToken = default);

    Task<OperationResult> MarkShippedAsync(int id, string? carrier, string? trackingNumber, string? version, CancellationToken cancellationToken = default);
}

public enum OrderFilter
{
    /// <summary>Ödenmiş, henüz kargoya verilmemiş (Paid, InProduction): satıcının yapılacaklar listesi.</summary>
    ToPrepare,
    Shipped,
    PendingPayment,

    /// <summary>Teslim edilmiş, iptal ya da iade.</summary>
    Closed,
    All,
}

public sealed record OrderCounts(int ToPrepare, int Shipped, int PendingPayment);

public sealed record SalesSummary(
    IReadOnlyList<Money> RevenueThisMonth,
    IReadOnlyList<Money> RevenueLastMonth,
    int OrdersThisMonth,
    int OrdersLastMonth,
    IReadOnlyList<SalesDay> Last30Days,
    IReadOnlyList<TopProduct> TopProducts)
{
    public int MaxDailyOrders => Last30Days.Count == 0 ? 0 : Last30Days.Max(d => d.Orders);
}

public sealed record SalesDay(DateOnly Date, int Orders);

public sealed record TopProduct(int ProductId, string Name, int Quantity);

public sealed record OrderListItem(
    int Id,
    string Number,
    DateTimeOffset PlacedAt,
    OrderStatus Status,
    string CustomerName,
    string CountryCode,
    int ItemCount,
    Money Total,
    int ProductionDaysMax);

public sealed record OrderAdminDetail(
    int Id,
    string Number,
    string Version,
    DateTimeOffset PlacedAt,
    OrderStatus Status,
    IReadOnlyList<OrderStatus> NextStatuses,
    string Culture,
    string Email,
    Address ShippingAddress,
    string? CustomerNote,
    string? Carrier,
    string? TrackingNumber,
    IReadOnlyList<OrderAdminLine> Lines,
    Money Subtotal,
    Money Shipping,
    Money Total,
    int ProductionDaysMax,
    IReadOnlyList<OrderStatusChangeView> History,
    IReadOnlyList<PaymentView> Payments);

public sealed record OrderAdminLine(int? ProductId, string Name, string Options, string? ImageUrl, int Quantity, Money UnitPrice, Money LineTotal);

public sealed record OrderStatusChangeView(OrderStatus From, OrderStatus To, DateTimeOffset At, string? Note);

public sealed record PaymentView(string Provider, PaymentStatus Status, Money Amount, string? ProviderPaymentId, DateTimeOffset CreatedAt);
