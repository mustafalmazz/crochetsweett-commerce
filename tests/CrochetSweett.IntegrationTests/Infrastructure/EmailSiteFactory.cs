using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;

namespace CrochetSweett.IntegrationTests.Infrastructure;

/// <summary>
/// E-postası "ayarlı" site: gönderilen iletiler her test sınıfı için geçici bir klasöre .eml olarak yazılır
/// (Email:PickupDirectory; gerçek SMTP'ye hiç gidilmez). Ödeme sağlayıcısı da sahtedir.
/// Satıcı adresi Email:SellerAddress'ten gelir.
/// </summary>
public class EmailSiteFactory : SiteFactory
{
    public const string SellerAddress = "seller@shop.test";

    public EmailSiteFactory()
    {
        PickupDirectory = Path.Combine(Path.GetTempPath(), "cs-mail-" + Guid.NewGuid().ToString("N"));
    }

    public FakePaymentGateway Gateway { get; } = new();

    public string PickupDirectory { get; protected init; }

    /// <summary>Boş ise satıcı adresi hiç ayarlanmaz (site künyesinde de yok).</summary>
    protected virtual string? Seller => SellerAddress;

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        base.ConfigureWebHost(builder);
        builder.UseSetting("Email:PickupDirectory", PickupDirectory);
        builder.UseSetting("Email:FromAddress", "shop@shop.test");
        if (Seller is not null)
        {
            builder.UseSetting("Email:SellerAddress", Seller);
        }
    }

    protected override void ConfigureServices(IServiceCollection services) =>
        services.AddSingleton<Application.Payments.IPaymentGateway>(Gateway);

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (Directory.Exists(PickupDirectory) && !File.Exists(PickupDirectory))
        {
            try
            {
                Directory.Delete(PickupDirectory, recursive: true);
            }
            catch (IOException)
            {
                // Geçici klasör; silinemezse işletim sistemi temizler.
            }
        }
    }
}

/// <summary>Satıcı adresi hiç tanımlı olmayan site (satıcı e-postaları atlanmalı).</summary>
public sealed class EmailNoSellerSiteFactory : EmailSiteFactory
{
    protected override string? Seller => null;
}

/// <summary>E-posta klasörü yazılamaz (adresi bir dosya): gönderim hep hata verir, sipariş akışı etkilenmemeli.</summary>
public sealed class EmailBrokenSiteFactory : EmailSiteFactory
{
    public EmailBrokenSiteFactory()
    {
        PickupDirectory = Path.Combine(Path.GetTempPath(), "cs-mail-broken-" + Guid.NewGuid().ToString("N") + ".file");
        File.WriteAllText(PickupDirectory, "bu bir klasör değil");
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (File.Exists(PickupDirectory))
        {
            File.Delete(PickupDirectory);
        }
    }
}
