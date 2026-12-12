using CrochetSweett.Application.Ordering;
using CrochetSweett.Domain.Ordering;
using Microsoft.AspNetCore.Mvc;

namespace CrochetSweett.Web.Areas.Admin.Controllers;

/// <summary>
/// Siparişler: varsayılan liste "Hazırlanacaklar" (ödenmiş, kargoya verilmemiş; en eskisi üstte).
/// Detayda bir sonraki adımlar düğme olarak çıkar; "Kargoya verildi" kargo firması + takip numarası ister.
/// </summary>
public sealed class OrdersController(IOrderAdminService orders) : AdminControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Index(OrderFilter filter = OrderFilter.ToPrepare, CancellationToken cancellationToken = default) =>
        View(new OrderListPage(filter, await orders.ListAsync(filter, cancellationToken), await orders.CountsAsync(cancellationToken)));

    [HttpGet]
    public async Task<IActionResult> Detail(int id, CancellationToken cancellationToken)
    {
        var order = await orders.GetAsync(id, cancellationToken);
        return order is null ? NotFound() : View(order);
    }

    /// <summary>Yazdırılabilir paket fişi: adres, ürünler, seçenekler, müşteri notu (fiyat yok; hediye paketlerinde de kullanılabilir).</summary>
    [HttpGet]
    public async Task<IActionResult> Slip(int id, CancellationToken cancellationToken)
    {
        var order = await orders.GetAsync(id, cancellationToken);
        return order is null ? NotFound() : View(order);
    }

    [HttpPost]
    public async Task<IActionResult> Status(int id, OrderStatus to, string? note, string? version, CancellationToken cancellationToken) =>
        await RunAsync(id, orders.ChangeStatusAsync(id, to, note, version, cancellationToken), $"Sipariş \"{OrderStatusLabels.Of(to)}\" olarak işaretlendi.", cancellationToken);

    [HttpPost]
    public async Task<IActionResult> Ship(int id, string? carrier, string? trackingNumber, string? version, CancellationToken cancellationToken) =>
        await RunAsync(id, orders.MarkShippedAsync(id, carrier, trackingNumber, version, cancellationToken), "Sipariş kargoya verildi olarak işaretlendi.", cancellationToken);

    private async Task<IActionResult> RunAsync(int id, Task<Application.Common.OperationResult> operation, string success, CancellationToken cancellationToken)
    {
        var result = await operation;
        if (result.IsNotFound)
        {
            return NotFound();
        }

        if (!Apply(result))
        {
            var order = await orders.GetAsync(id, cancellationToken);
            return order is null ? NotFound() : View(nameof(Detail), order);
        }

        Flash(success);
        return RedirectToAction(nameof(Detail), new { id });
    }
}

public sealed record OrderListPage(OrderFilter Filter, IReadOnlyList<OrderListItem> Orders, OrderCounts Counts);

/// <summary>Admin'de durumların Türkçe adları ve rozet renkleri.</summary>
public static class OrderStatusLabels
{
    public static string Of(OrderStatus status) => status switch
    {
        OrderStatus.PendingPayment => "Ödeme bekleniyor",
        OrderStatus.Paid => "Ödendi",
        OrderStatus.InProduction => "Üretimde",
        OrderStatus.Shipped => "Kargoda",
        OrderStatus.Delivered => "Teslim edildi",
        OrderStatus.Cancelled => "İptal edildi",
        OrderStatus.Refunded => "İade edildi",
        _ => status.ToString(),
    };

    /// <summary>Durumu ilerleten düğmenin metni.</summary>
    public static string Action(OrderStatus to) => to switch
    {
        OrderStatus.InProduction => "Üretime başladım",
        OrderStatus.Shipped => "Kargoya verdim",
        OrderStatus.Delivered => "Teslim edildi",
        OrderStatus.Cancelled => "Siparişi iptal et",
        OrderStatus.Refunded => "İade edildi olarak işaretle",
        _ => Of(to),
    };

    public static string Badge(OrderStatus status) => status switch
    {
        OrderStatus.PendingPayment => "badge--sun",
        OrderStatus.Paid => "badge--berry",
        OrderStatus.Cancelled or OrderStatus.Refunded => "badge--paper",
        _ => "badge--sage",
    };
}
