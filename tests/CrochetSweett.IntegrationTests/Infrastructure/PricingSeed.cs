using System.Net;
using CrochetSweett.Application.Catalog;
using CrochetSweett.Domain.Common;
using Microsoft.Extensions.DependencyInjection;

namespace CrochetSweett.IntegrationTests.Infrastructure;

/// <summary>Dolar fiyatı / kur testleri için yardımcılar: admin servisleri üzerinden ürün oluşturma ve bakım işini çalıştırma.</summary>
internal static class PricingSeed
{
    /// <summary>Kategorisi olan, fiyatsız bir taslak ürün açar.</summary>
    public static async Task<int> DraftAsync(SiteFactory factory)
    {
        ArgumentNullException.ThrowIfNull(factory);
        await using var scope = factory.Services.CreateAsyncScope();
        var token = Guid.NewGuid().ToString("N")[..8];
        var category = await scope.ServiceProvider.GetRequiredService<ICategoryAdminService>()
            .CreateAsync(new CategoryInput { NameTr = "Kategori " + token, NameEn = "Category " + token });
        Assert.True(category.Succeeded);
        var created = await scope.ServiceProvider.GetRequiredService<IProductAdminService>()
            .CreateDraftAsync(new ProductCreateInput { CategoryId = category.Id!.Value, NameTr = "Ürün " + token, NameEn = "Product " + token });
        Assert.True(created.Succeeded);
        return created.Id!.Value;
    }

    public static async Task<ProductEditView> ViewAsync(SiteFactory factory, int productId)
    {
        ArgumentNullException.ThrowIfNull(factory);
        await using var scope = factory.Services.CreateAsyncScope();
        return (await scope.ServiceProvider.GetRequiredService<IProductAdminService>().GetAsync(productId))!;
    }

    /// <summary>Yalnızca dolar fiyatını (ve isteğe bağlı eski fiyatı) servis üzerinden kaydeder.</summary>
    public static async Task SetUsdAsync(SiteFactory factory, int productId, decimal usd, decimal? compareAt = null)
    {
        ArgumentNullException.ThrowIfNull(factory);
        await using var scope = factory.Services.CreateAsyncScope();
        var service = scope.ServiceProvider.GetRequiredService<IProductAdminService>();
        var result = await service.SetPricesAsync(productId, new ProductPricesInput
        {
            Version = (await service.GetAsync(productId))!.Version,
            Prices = [new PriceInput { Currency = Currency.USD, Amount = usd, CompareAtAmount = compareAt }],
        });
        Assert.True(result.Succeeded);
    }

    /// <summary>Bir seçenek grubu ve içinde dolar farkı olan bir değer ekler.</summary>
    public static async Task AddOptionAsync(SiteFactory factory, int productId, decimal usdAdjustment)
    {
        ArgumentNullException.ThrowIfNull(factory);
        await using var scope = factory.Services.CreateAsyncScope();
        var service = scope.ServiceProvider.GetRequiredService<IProductAdminService>();
        Assert.True((await service.AddOptionGroupAsync(productId, new OptionGroupInput
        {
            NameTr = "Beden",
            NameEn = "Size",
            Version = (await service.GetAsync(productId))!.Version,
        })).Succeeded);
        var groupId = (await service.GetAsync(productId))!.OptionGroups.Single().Id;
        Assert.True((await service.AddOptionValueAsync(productId, groupId, new OptionValueInput
        {
            LabelTr = "Büyük",
            LabelEn = "Large",
            Version = (await service.GetAsync(productId))!.Version,
            Adjustments = [new AdjustmentInput { Currency = Currency.USD, Amount = usdAdjustment }],
        })).Succeeded);
    }

    public static decimal? Amount(ProductEditView view, Currency currency) =>
        view.Prices.Single(p => p.Currency == currency).Amount;

    public static decimal? Adjustment(ProductEditView view, Currency currency) =>
        view.OptionGroups.Single().Values.Single().Adjustments.Single(a => a.Currency == currency).Amount;

    /// <summary>/jobs/maintenance'ı anahtarla çağırır; 200 beklenir.</summary>
    public static async Task RunJobAsync(SiteFactory factory)
    {
        ArgumentNullException.ThrowIfNull(factory);
        using var request = new HttpRequestMessage(HttpMethod.Get, "/jobs/maintenance");
        request.Headers.Add("X-Job-Key", SiteFactory.JobKey);
        using var response = await factory.CreateBrowser().SendAsync(request);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }
}
