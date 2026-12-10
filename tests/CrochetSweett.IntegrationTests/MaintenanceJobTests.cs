using System.Net;
using System.Text.Json;
using CrochetSweett.Application.Payments;
using CrochetSweett.Domain.Ordering;
using CrochetSweett.Infrastructure.Persistence;
using CrochetSweett.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static CrochetSweett.IntegrationTests.Infrastructure.PaymentFlowClient;
using static CrochetSweett.IntegrationTests.Infrastructure.ShopClient;

namespace CrochetSweett.IntegrationTests;

/// <summary>Cron ile çağrılan bakım işi: anahtar koruması, ödemelerin sonradan sorulması, ödenmemiş siparişlerin iptali, sepet temizliği.</summary>
public sealed class MaintenanceJobTests : IClassFixture<PaymentSiteFactory>
{
    private readonly PaymentSiteFactory _factory;

    public MaintenanceJobTests(PaymentSiteFactory factory)
    {
        _factory = factory;
        _factory.Gateway.Reset();
    }

    [Theory]
    [InlineData("/jobs/maintenance")]
    [InlineData("/jobs/maintenance?key=wrong")]
    public async Task Without_the_right_key_the_job_does_not_exist(string url)
    {
        using var response = await _factory.CreateBrowser().GetAsync(url);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Payment_of_a_customer_who_never_came_back_is_confirmed()
    {
        var seed = await StorefrontSeed.ProductAsync(_factory);
        var client = _factory.CreateBrowser();
        using var placed = await CheckoutAsync(client, seed);
        var request = _factory.Gateway.Initialized.Last();
        await AgePaymentsAsync(request.BasketId, TimeSpan.FromHours(1));

        var report = await RunJobAsync();

        Assert.True(report.GetProperty("paymentsConfirmed").GetInt32() >= 1);
        Assert.Equal(OrderStatus.Paid, await StatusAsync(request.BasketId));
        Assert.DoesNotContain(seed.NameEn, await GetHtmlAsync(client, "/en/cart"), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Customer_still_on_the_payment_page_is_left_alone()
    {
        var seed = await StorefrontSeed.ProductAsync(_factory);
        using var placed = await CheckoutAsync(_factory.CreateBrowser(), seed);
        var request = _factory.Gateway.Initialized.Last();

        await RunJobAsync();

        Assert.Equal(OrderStatus.PendingPayment, await StatusAsync(request.BasketId));
        Assert.Equal(PaymentStatus.Pending, (await PaymentsAsync(request.BasketId)).Single());
    }

    [Fact]
    public async Task Unpaid_order_is_cancelled_after_three_days()
    {
        var seed = await StorefrontSeed.ProductAsync(_factory);
        _factory.Gateway.Outcome = r => new GatewayResult(GatewayPaymentStatus.Failed, null, null, null, null, "Ödeme bulunamadı");
        using var placed = await CheckoutAsync(_factory.CreateBrowser(), seed);
        var request = _factory.Gateway.Initialized.Last();
        await AgePaymentsAsync(request.BasketId, TimeSpan.FromHours(1));
        await AgeOrderAsync(request.BasketId, TimeSpan.FromDays(4));

        await RunJobAsync();

        Assert.Equal(OrderStatus.Cancelled, await StatusAsync(request.BasketId));
        Assert.Equal(PaymentStatus.Failed, (await PaymentsAsync(request.BasketId)).Single());
        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var order = await db.Orders.Include(o => o.StatusChanges).SingleAsync(o => o.Number == request.BasketId);
        Assert.Contains("otomatik iptal", Assert.Single(order.StatusChanges).Note, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Order_with_a_payment_under_review_is_not_cancelled()
    {
        var seed = await StorefrontSeed.ProductAsync(_factory);
        _factory.Gateway.Outcome = r => FakePaymentGateway.Success(r) with { Status = GatewayPaymentStatus.InReview };
        using var placed = await CheckoutAsync(_factory.CreateBrowser(), seed);
        var request = _factory.Gateway.Initialized.Last();
        await AgePaymentsAsync(request.BasketId, TimeSpan.FromHours(1));
        await AgeOrderAsync(request.BasketId, TimeSpan.FromDays(4));

        var report = await RunJobAsync();

        Assert.True(report.GetProperty("paymentsUnresolved").GetInt32() >= 1);
        Assert.Equal(OrderStatus.PendingPayment, await StatusAsync(request.BasketId));
        Assert.Equal(PaymentStatus.Pending, (await PaymentsAsync(request.BasketId)).Single());
    }

    [Fact]
    public async Task Abandoned_carts_are_deleted_and_recent_ones_kept()
    {
        var seed = await StorefrontSeed.ProductAsync(_factory);
        var oldShopper = _factory.CreateBrowser();
        var newShopper = _factory.CreateBrowser();
        await AddToCartAsync(oldShopper, seed);
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            // Bu sınıfın testleri sırayla çalışır: en son açılan sepet eski müşterininki.
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var oldCart = await db.Carts.OrderByDescending(c => c.CreatedAt).Select(c => c.Id).FirstAsync();
            await db.Carts.Where(c => c.Id == oldCart)
                .ExecuteUpdateAsync(s => s.SetProperty(c => c.UpdatedAt, c => c.UpdatedAt.AddDays(-31)));
        }

        await AddToCartAsync(newShopper, seed);

        var report = await RunJobAsync();

        Assert.True(report.GetProperty("cartsDeleted").GetInt32() >= 1);
        Assert.DoesNotContain(seed.NameEn, await GetHtmlAsync(oldShopper, "/en/cart"), StringComparison.Ordinal);
        Assert.Contains(seed.NameEn, await GetHtmlAsync(newShopper, "/en/cart"), StringComparison.Ordinal);
    }

    private async Task<JsonElement> RunJobAsync()
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "/jobs/maintenance");
        request.Headers.Add("X-Job-Key", SiteFactory.JobKey);
        using var response = await _factory.CreateBrowser().SendAsync(request);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(response.Headers.CacheControl?.NoStore);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return document.RootElement.Clone();
    }

    private async Task AgePaymentsAsync(string number, TimeSpan age)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var orderId = await db.Orders.Where(o => o.Number == number).Select(o => o.Id).SingleAsync();
        await db.Set<Payment>().Where(p => EF.Property<int>(p, "OrderId") == orderId)
            .ExecuteUpdateAsync(s => s.SetProperty(p => p.CreatedAt, p => p.CreatedAt.AddMinutes(-age.TotalMinutes)));
    }

    private async Task AgeOrderAsync(string number, TimeSpan age)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await db.Orders.Where(o => o.Number == number)
            .ExecuteUpdateAsync(s => s.SetProperty(o => o.CreatedAt, o => o.CreatedAt.AddMinutes(-age.TotalMinutes)));
    }

    private async Task<OrderStatus> StatusAsync(string number)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return await db.Orders.Where(o => o.Number == number).Select(o => o.Status).SingleAsync();
    }

    private async Task<List<PaymentStatus>> PaymentsAsync(string number)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var order = await db.Orders.AsNoTracking().Include(o => o.Payments).SingleAsync(o => o.Number == number);
        return [.. order.Payments.OrderBy(p => p.Id).Select(p => p.Status)];
    }
}
