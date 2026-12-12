using System.Net;
using CrochetSweett.Domain.Common;
using CrochetSweett.Domain.Ordering;
using CrochetSweett.Infrastructure.Persistence;
using CrochetSweett.IntegrationTests.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using static CrochetSweett.IntegrationTests.Infrastructure.ShopClient;

namespace CrochetSweett.IntegrationTests;

/// <summary>Admin paket fişi: yetki, içerik (fiyat yok, siparişin dili, not) ve sipariş detayındaki yazdır düğmesi. Her test en fazla bir admin girişi yapar.</summary>
public sealed class AdminPackingSlipTests(SiteFactory factory) : IClassFixture<SiteFactory>
{
    private const decimal UnitPrice = 8765.5m; // 3 adet = 26296,5

    [Fact]
    public async Task Anonymous_visitor_is_redirected_to_login_for_a_slip()
    {
        var seeded = await PlaceAsync("en", OrderStatus.Paid, Currency.USD, null);

        using var response = await factory.CreateBrowser().GetAsync($"/admin/orders/slip/{seeded.OrderId}");

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Contains("/admin/account/login", response.Headers.Location?.OriginalString, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Slip_lists_what_to_pack_without_prices_in_the_language_of_the_order()
    {
        var u = Guid.NewGuid().ToString("N")[..8];
        var turkish = await PlaceAsync("tr", OrderStatus.Paid, Currency.TRY, "Hediye paketi lütfen " + u);
        var english = await PlaceAsync("en", OrderStatus.Paid, Currency.USD, null);
        var admin = await LoggedInAsync();

        var tr = await GetHtmlAsync(admin, $"/admin/orders/slip/{turkish.OrderId}");
        var en = await GetHtmlAsync(admin, $"/admin/orders/slip/{english.OrderId}");

        foreach (var (html, product) in new[] { (tr, turkish.Product), (en, english.Product) })
        {
            Assert.Contains("Ada Lovelace", html, StringComparison.Ordinal);
            Assert.Contains("Unter den Linden 1", html, StringComparison.Ordinal);
            Assert.Contains("10117 Berlin", html, StringComparison.Ordinal);
            Assert.Contains(product, html, StringComparison.Ordinal);
            Assert.Contains("Renk: Ahududu · Beden: Küçük", html, StringComparison.Ordinal);
            Assert.Contains("<td class=\"slip__qty\">3</td>", html, StringComparison.Ordinal);
            Assert.Contains("noindex", html, StringComparison.Ordinal);
            Assert.DoesNotContain("<header class=\"site-header", html, StringComparison.Ordinal); // site düzeni yok (Layout = null)
            Assert.DoesNotContain(" style=\"", html, StringComparison.Ordinal);
            foreach (var price in new[] { "₺", "$", "€", "8765", "8.765", "8,765", "26296", "26.296", "26,296" })
            {
                Assert.DoesNotContain(price, html, StringComparison.Ordinal);
            }
        }

        Assert.Contains("lang=\"tr\"", tr, StringComparison.Ordinal);
        Assert.Contains("Teşekkür ederiz", tr, StringComparison.Ordinal);
        Assert.Contains("Teslimat adresi", tr, StringComparison.Ordinal);
        Assert.DoesNotContain("Thank you", tr, StringComparison.Ordinal);
        Assert.Contains("Hediye paketi lütfen " + u, tr, StringComparison.Ordinal);
        Assert.Contains("Müşteri notu", tr, StringComparison.Ordinal);

        Assert.Contains("lang=\"en\"", en, StringComparison.Ordinal);
        Assert.Contains("Thank you", en, StringComparison.Ordinal);
        Assert.Contains("Ship to", en, StringComparison.Ordinal);
        Assert.DoesNotContain("Teşekkür ederiz", en, StringComparison.Ordinal);
        Assert.DoesNotContain("Müşteri notu", en, StringComparison.Ordinal);
        Assert.DoesNotContain("Customer note", en, StringComparison.Ordinal); // not yok: bölüm de yok
        Assert.Contains("GERMANY", en, StringComparison.Ordinal);

        using var missing = await admin.GetAsync("/admin/orders/slip/2000000000");
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
    }

    [Fact]
    public async Task Print_button_is_on_the_detail_page_only_after_payment()
    {
        var pending = await PlaceAsync("en", OrderStatus.PendingPayment, Currency.USD, null);
        var cancelled = await PlaceAsync("en", OrderStatus.Cancelled, Currency.USD, null);
        var paid = await PlaceAsync("en", OrderStatus.Paid, Currency.USD, null);
        var shipped = await PlaceAsync("tr", OrderStatus.Shipped, Currency.TRY, null);
        var admin = await LoggedInAsync();

        var pendingPage = await GetHtmlAsync(admin, $"/admin/orders/detail/{pending.OrderId}");
        var cancelledPage = await GetHtmlAsync(admin, $"/admin/orders/detail/{cancelled.OrderId}");
        var paidPage = await GetHtmlAsync(admin, $"/admin/orders/detail/{paid.OrderId}");
        var shippedPage = await GetHtmlAsync(admin, $"/admin/orders/detail/{shipped.OrderId}");

        Assert.DoesNotContain("Paket fişi yazdır", pendingPage, StringComparison.Ordinal);
        Assert.DoesNotContain("Paket fişi yazdır", cancelledPage, StringComparison.Ordinal);
        Assert.Contains("Paket fişi yazdır", paidPage, StringComparison.Ordinal);
        Assert.Contains($"href=\"/admin/Orders/Slip/{paid.OrderId}\"", paidPage, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Paket fişi yazdır", shippedPage, StringComparison.Ordinal);
    }

    private async Task<Placed> PlaceAsync(string culture, OrderStatus status, Currency currency, string? note)
    {
        var u = Guid.NewGuid().ToString("N")[..8];
        var category = await CatalogSeed.CategoryAsync(factory, "Slip " + u, "Fiş " + u);
        var product = await CatalogSeed.ProductAsync(factory, category, "Piece " + u, "Parça " + u);

        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var now = DateTimeOffset.UtcNow;
        var buyer = new Address("Ada Lovelace", "+49 30 1234567", "Unter den Linden 1", null, "Berlin", null, "10117", "DE");
        var line = new OrderLine(product.Id, "Piece " + u, "Renk: Ahududu · Beden: Küçük", null, new Money(UnitPrice, currency), 3, 5);
        var (order, _) = Order.Place(culture, "ada@example.com", buyer, [line], Money.Zero(currency), note, now);

        switch (status)
        {
            case OrderStatus.Paid:
                order.ChangeStatus(OrderStatus.Paid, now);
                break;
            case OrderStatus.Shipped:
                order.ChangeStatus(OrderStatus.Paid, now);
                order.MarkShipped("PTT", "RR123", now);
                break;
            case OrderStatus.Cancelled:
                order.ChangeStatus(OrderStatus.Cancelled, now);
                break;
        }

        db.Orders.Add(order);
        await db.SaveChangesAsync();
        return new Placed(order.Id, "Piece " + u);
    }

    private sealed record Placed(int OrderId, string Product);

    private async Task<HttpClient> LoggedInAsync()
    {
        var client = factory.CreateBrowser();
        var token = await Forms.GetAntiforgeryTokenAsync(client, "/admin/account/login");
        using var login = await PostAsync(client, "/admin/account/login", token, new()
        {
            ["Email"] = SiteFactory.AdminEmail,
            ["Password"] = SiteFactory.AdminPassword,
        });
        Assert.Equal(HttpStatusCode.Redirect, login.StatusCode);
        return client;
    }
}
