using CrochetSweett.Application.Shopping;
using CrochetSweett.Web.Shopping;
using Microsoft.AspNetCore.Mvc;

namespace CrochetSweett.Web.ViewComponents;

/// <summary>
/// Başlıktaki sepet bağlantısı ve adet rozeti. htmx yanıtlarında outOfBand ile yeniden basılır
/// (hx-swap-oob): sayfa yenilenmeden sayı güncellenir. Sayı verilirse sorgu yapılmaz.
/// </summary>
public sealed class CartLinkViewComponent(ICartService carts) : ViewComponent
{
    public async Task<IViewComponentResult> InvokeAsync(bool outOfBand = false, int? count = null) =>
        View(new CartLinkModel(count ?? await carts.CountAsync(CartCookie.Read(HttpContext), HttpContext.RequestAborted), outOfBand));
}

public sealed record CartLinkModel(int Count, bool OutOfBand);
