using System.Globalization;
using System.Net;
using CrochetSweett.Application.Activity;
using CrochetSweett.Application.Catalog;
using CrochetSweett.Application.Content;
using CrochetSweett.Application.Payments;
using CrochetSweett.Domain.Catalog;
using CrochetSweett.Domain.Common;
using CrochetSweett.Domain.Content;
using CrochetSweett.Domain.Ordering;
using CrochetSweett.Infrastructure.Persistence;
using CrochetSweett.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static CrochetSweett.IntegrationTests.Infrastructure.ActivityProbe;
using static CrochetSweett.IntegrationTests.Infrastructure.ShopClient;

namespace CrochetSweett.IntegrationTests;

/// <summary>
/// İşlem kayıtları: veri değişiklikleri SaveChanges sırasında kendiliğinden, elle yazılanlar WriteAsync ile kaydolur.
/// Sınıf tek veritabanını paylaşır; her test kendi benzersiz adı/numarası üzerinden arar.
/// </summary>
public sealed class ActivityLogTests : IClassFixture<PaymentSiteFactory>
{
    private readonly PaymentSiteFactory _factory;

    public ActivityLogTests(PaymentSiteFactory factory)
    {
        _factory = factory;
        _factory.Gateway.Reset();
    }

    [Fact]
    public async Task Changing_a_product_price_writes_a_single_record_with_old_and_new_values()
    {
        // Kur önceden alınmış olsun (ilk kur alımının kayıt davranışı PricingTests'te ayrıca sınanır).
        await using (var rateScope = _factory.Services.CreateAsyncScope())
        {
            Assert.NotNull(await rateScope.ServiceProvider.GetRequiredService<CrochetSweett.Application.Pricing.IExchangeRateService>().EnsureAsync());
        }

        var seed = await StorefrontSeed.ProductAsync(_factory);
        var admin = await NotificationProbe.AdminAsync(_factory);
        var lastId = await LastIdAsync(_factory);
        var editUrl = $"/admin/products/edit/{seed.ProductId}";

        using var response = await PostAsync(admin, $"/admin/products/prices/{seed.ProductId}", await Forms.GetAntiforgeryTokenAsync(admin, editUrl), new()
        {
            ["Version"] = await ProductVersionAsync(seed.ProductId),
            ["Prices[0].Currency"] = "USD",
            ["Prices[0].Amount"] = "70",
        });

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        var record = Assert.Single(await AfterAsync(_factory, lastId, seed.NameTr));
        Assert.Equal(ActivityCategory.Catalog, record.Category);
        Assert.Equal(ActivityLevel.Info, record.Level);
        Assert.Equal("Ürün güncellendi", record.Summary);
        Assert.Equal(seed.NameTr, record.Subject);
        Assert.Equal(SiteFactory.AdminEmail, record.Actor);

        // Dolar 60 → 70; TL ve euro kurla (1 $ = 40 ₺ = 0,9 €) aynı kayıtta: 2.800 ₺, 63 €.
        Assert.Contains(new ActivityChange("Fiyat (USD)", "60,00", "70,00"), record.Changes);
        Assert.Contains(new ActivityChange("Fiyat (TRY)", "2.000,00", "2.800,00"), record.Changes);
        Assert.Contains(new ActivityChange("Fiyat (EUR)", "55,00", "63,00"), record.Changes);
    }

    [Fact]
    public async Task Changing_the_category_of_a_product_shows_category_names_not_ids()
    {
        var seed = await StorefrontSeed.ProductAsync(_factory);
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var (oldName, newCategoryId, newName) = await NewCategoryAsync(seed.CategoryId, suffix);
        var admin = await NotificationProbe.AdminAsync(_factory);
        var lastId = await LastIdAsync(_factory);

        using var response = await SaveDetailsAsync(admin, seed, newCategoryId);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        var record = Assert.Single(await AfterAsync(_factory, lastId, seed.NameTr));
        var change = Assert.Single(record.Changes);
        Assert.Equal(new ActivityChange("Kategori", oldName, newName), change);
    }

    [Fact]
    public async Task Saving_a_product_without_changes_writes_no_record_even_when_the_browser_sends_crlf()
    {
        var seed = await StorefrontSeed.ProductAsync(_factory);
        var admin = await NotificationProbe.AdminAsync(_factory);
        var lastId = await LastIdAsync(_factory);

        // Açıklamalar veritabanındakiyle aynı; tarayıcı satır sonlarını \r\n gönderir.
        using var response = await SaveDetailsAsync(admin, seed, seed.CategoryId);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Empty(await AfterAsync(_factory, lastId, seed.NameTr));
    }

    [Fact]
    public async Task Adding_and_deleting_a_faq_entry_are_recorded()
    {
        var admin = await NotificationProbe.AdminAsync(_factory);
        var question = "Kargo ne kadar sürer? " + Unique();
        var token = await Forms.GetAntiforgeryTokenAsync(admin, "/admin/faq/create");

        using (var added = await PostAsync(admin, "/admin/faq/save", token, new()
        {
            ["QuestionTr"] = question,
            ["QuestionEn"] = "How long does shipping take?",
            ["AnswerTr"] = "Yaklaşık bir hafta.",
            ["AnswerEn"] = "About a week.",
            ["SortOrder"] = "3",
        }))
        {
            Assert.Equal(HttpStatusCode.Redirect, added.StatusCode);
        }

        var id = await FaqIdAsync(question);
        using (var deleted = await PostAsync(admin, $"/admin/faq/delete/{id}", token, []))
        {
            Assert.Equal(HttpStatusCode.Redirect, deleted.StatusCode);
        }

        var records = await FindAsync(_factory, question);
        Assert.Equal(["SSS sorusu eklendi", "SSS sorusu silindi"], records.OrderBy(r => r.Id).Select(r => r.Summary));
        Assert.All(records, r =>
        {
            Assert.Equal(ActivityCategory.Content, r.Category);
            Assert.Equal(question, r.Subject);
            Assert.Equal(SiteFactory.AdminEmail, r.Actor);
        });
    }

    [Fact]
    public async Task Customer_order_is_recorded_without_any_personal_data()
    {
        var seed = await StorefrontSeed.ProductAsync(_factory);
        var lastId = await LastIdAsync(_factory);

        using var placed = await PaymentFlowClient.CheckoutAsync(_factory.CreateBrowser(), seed);

        var request = _factory.Gateway.Initialized.Last();
        var accessKey = System.Web.HttpUtility.ParseQueryString(request.CallbackUrl.Query)["key"];
        Assert.False(string.IsNullOrEmpty(accessKey));
        var records = await AfterAsync(_factory, lastId);

        var order = Assert.Single(records, r => r.Summary == "Yeni sipariş oluşturuldu");
        Assert.Equal(ActivityCategory.Order, order.Category);
        Assert.Equal(request.BasketId, order.Subject);
        Assert.Equal("Müşteri", order.Actor);
        Assert.Null(order.Ip);
        Assert.Contains(records, r => r.Summary == "Ödeme başlatıldı" && r.Subject == request.BasketId);

        string[] secrets = ["Ada Lovelace", "Lovelace", "ada@example.com", "+49 30 1234567", "Unter den Linden", "Berlin", "10117", accessKey];
        Assert.All(records, r =>
        {
            var text = Flatten(r);
            foreach (var secret in secrets)
            {
                Assert.DoesNotContain(secret, text, StringComparison.OrdinalIgnoreCase);
            }
        });
    }

    [Fact]
    public async Task Contact_message_and_custom_request_are_recorded_without_the_customers_words()
    {
        var lastId = await LastIdAsync(_factory);
        var id = Unique();
        var client = _factory.CreateBrowser();
        var token = await Forms.GetAntiforgeryTokenAsync(client, "/en/contact");
        using (var sent = await PostAsync(client, "/en/contact", token, new()
        {
            ["Form.Name"] = "Zeynep " + id,
            ["Form.Email"] = id + "@example.com",
            ["Form.Message"] = "Where is my parcel " + id,
        }))
        {
            Assert.Equal(HttpStatusCode.Redirect, sent.StatusCode);
        }

        var quote = await NotificationProbe.SubmitCustomRequestAsync(_factory);

        var records = await AfterAsync(_factory, lastId);
        var message = Assert.Single(records, r => r.Summary == "Yeni mesaj geldi");
        Assert.Equal(ActivityCategory.Customer, message.Category);
        Assert.Equal("Müşteri", message.Actor);
        Assert.Null(message.Ip);
        var request = Assert.Single(records, r => r.Summary == "Yeni özel sipariş talebi geldi");
        Assert.Equal(quote.Number, request.Subject);
        Assert.Equal("Müşteri", request.Actor);
        Assert.Null(request.Ip);

        string[] secrets = ["Zeynep", id, "Where is my parcel", "Can Yılmaz", quote.Email, "sage green bunny"];
        Assert.All(records, r =>
        {
            var text = Flatten(r);
            foreach (var secret in secrets)
            {
                Assert.DoesNotContain(secret, text, StringComparison.OrdinalIgnoreCase);
            }
        });
    }

    [Fact]
    public async Task Seller_moving_an_order_forward_is_recorded_with_old_and_new_status()
    {
        var seed = await StorefrontSeed.ProductAsync(_factory);
        var (number, _) = await PaymentFlowClient.PaidOrderAsync(_factory, seed);
        var id = await NotificationProbe.OrderIdAsync(_factory, number);
        var admin = await NotificationProbe.AdminAsync(_factory);
        var detailUrl = $"/admin/orders/detail/{id}";
        var version = NotificationProbe.VersionOf(await GetHtmlAsync(admin, detailUrl));
        var lastId = await LastIdAsync(_factory);

        using var response = await PostAsync(admin, $"/admin/orders/status/{id}", await Forms.GetAntiforgeryTokenAsync(admin, detailUrl), new()
        {
            ["to"] = nameof(OrderStatus.InProduction),
            ["version"] = version,
        });

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        var record = Assert.Single(await AfterAsync(_factory, lastId, number), r => r.Category == ActivityCategory.Order);
        Assert.Equal("Sipariş: Üretimde", record.Summary);
        Assert.Equal(SiteFactory.AdminEmail, record.Actor);
        Assert.Equal(id, record.SubjectId);
        Assert.Contains(new ActivityChange("Durum", "Ödendi", "Üretimde"), record.Changes);
    }

    [Fact]
    public async Task Successful_payment_is_recorded_as_info()
    {
        var seed = await StorefrontSeed.ProductAsync(_factory);

        var (number, _) = await PaymentFlowClient.PaidOrderAsync(_factory, seed);

        var records = await FindAsync(_factory, number);
        var paid = Assert.Single(records, r => r.Summary == "Ödeme alındı");
        Assert.Equal(ActivityCategory.Payment, paid.Category);
        Assert.Equal(ActivityLevel.Info, paid.Level);
        Assert.Equal(number, paid.Subject);
        Assert.Contains(records, r => r.Summary == "Ödeme başlatıldı");
    }

    [Fact]
    public async Task Failed_payment_is_recorded_as_a_warning()
    {
        var seed = await StorefrontSeed.ProductAsync(_factory);
        using var placed = await PaymentFlowClient.CheckoutAsync(_factory.CreateBrowser(), seed);
        var request = _factory.Gateway.Initialized.Last();
        _factory.Gateway.Outcome = r => new GatewayResult(GatewayPaymentStatus.Failed, r.ConversationId, r.BasketId, null, null, "Kart reddedildi");

        using var back = await PaymentFlowClient.ReturnFromProviderAsync(_factory.CreateBrowser(), request.CallbackUrl.PathAndQuery, FakePaymentGateway.TokenOf(request));

        Assert.Equal(HttpStatusCode.Redirect, back.StatusCode);
        var failed = Assert.Single(await FindAsync(_factory, request.BasketId), r => r.Summary == "Ödeme başarısız oldu");
        Assert.Equal(ActivityCategory.Payment, failed.Category);
        Assert.Equal(ActivityLevel.Warning, failed.Level);
        Assert.Equal(request.BasketId, failed.Subject);
        Assert.DoesNotContain("Kart reddedildi", Flatten(failed), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Amount_mismatch_is_recorded_as_an_error_for_the_seller_to_check()
    {
        var seed = await StorefrontSeed.ProductAsync(_factory);
        using var placed = await PaymentFlowClient.CheckoutAsync(_factory.CreateBrowser(), seed);
        var request = _factory.Gateway.Initialized.Last();
        _factory.Gateway.Outcome = r => FakePaymentGateway.Success(r) with { Paid = new Money(1m, Currency.USD) };

        using var back = await PaymentFlowClient.ReturnFromProviderAsync(_factory.CreateBrowser(), request.CallbackUrl.PathAndQuery, FakePaymentGateway.TokenOf(request));

        Assert.Equal(HttpStatusCode.Redirect, back.StatusCode);
        var error = Assert.Single(await FindAsync(_factory, request.BasketId), r => r.Level == ActivityLevel.Error);
        Assert.Equal(ActivityCategory.Payment, error.Category);
        Assert.Contains("tutar siparişle uyuşmuyor", error.Summary, StringComparison.Ordinal);
        Assert.Equal(request.BasketId, error.Subject);
        Assert.Contains(error.Changes, c => c.Field == "iyzico ödeme no" && c.New == "pay-" + request.ConversationId[..8]);
    }

    [Fact]
    public async Task Unexpected_error_is_recorded_without_the_query_string_or_the_exception_message()
    {
        var seed = await StorefrontSeed.ProductAsync(_factory);
        using var placed = await PaymentFlowClient.CheckoutAsync(_factory.CreateBrowser(), seed);
        var request = _factory.Gateway.Initialized.Last();
        _factory.Gateway.Outcome = _ => throw new InvalidOperationException("gizli-ayrinti");

        using var back = await PaymentFlowClient.ReturnFromProviderAsync(_factory.CreateBrowser(), request.CallbackUrl.PathAndQuery, FakePaymentGateway.TokenOf(request));

        Assert.Equal(HttpStatusCode.InternalServerError, back.StatusCode);
        var error = Assert.Single(await FindAsync(_factory, request.BasketId), r => r.Summary == "Sitede beklenmeyen hata");
        Assert.Equal(ActivityLevel.Error, error.Level);
        Assert.Equal("POST " + request.CallbackUrl.AbsolutePath, error.Subject);
        Assert.Equal(new ActivityChange("Hata türü", null, nameof(InvalidOperationException)), Assert.Single(error.Changes));
        Assert.DoesNotContain("gizli-ayrinti", Flatten(error), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Failed_save_leaves_no_record_and_does_not_leak_it_into_the_next_save()
    {
        var placed = await OrderSeed.PlaceAsync(_factory, TimeProvider.System.GetUtcNow(), OrderStatus.Paid, Currency.TRY, new OrderSeed.LineSpec(null, "Özel dikiş", 1, 100m));
        var now = TimeProvider.System.GetUtcNow();
        var lastId = await LastIdAsync(_factory);

        await using var firstScope = _factory.Services.CreateAsyncScope();
        await using var secondScope = _factory.Services.CreateAsyncScope();
        var first = firstScope.ServiceProvider.GetRequiredService<AppDbContext>();
        var second = secondScope.ServiceProvider.GetRequiredService<AppDbContext>();
        var staleOrder = await first.Orders.SingleAsync(o => o.Id == placed.OrderId);
        var freshOrder = await second.Orders.SingleAsync(o => o.Id == placed.OrderId);

        freshOrder.ChangeStatus(OrderStatus.InProduction, now);
        await second.SaveChangesAsync();

        // Eski kopyadan iptal: eşzamanlılık çakışması. Kayıt yazılmamış olmalı.
        staleOrder.ChangeStatus(OrderStatus.Cancelled, now);
        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => first.SaveChangesAsync());
        Assert.DoesNotContain(await AfterAsync(_factory, lastId, placed.Number), r => r.Summary == "Sipariş: İptal edildi");

        // Aynı bağlam başka bir şeyi kaydederse, başarısız denemenin kaydı da yazılmamalı.
        var pending = first.ChangeTracker.Entries().Where(e => e.Metadata.ClrType.Name == "ActivityRecord" && e.State == EntityState.Added).ToList();
        Assert.True(pending.Count == 0, $"Başarısız kayıttan sonra bağlamda {pending.Count} bekleyen işlem kaydı kaldı.");
        foreach (var entry in first.ChangeTracker.Entries().Where(e => e.Metadata.ClrType.Name != "ActivityRecord").ToList())
        {
            entry.State = EntityState.Detached;
        }

        var question = "Çakışma sonrası soru " + Unique();
        first.FaqItems.Add(FaqItem.Create(new LocalizedText("Question " + question, question), new LocalizedText("Answer", "Cevap"), 0));
        await first.SaveChangesAsync();

        var all = await AfterAsync(_factory, lastId);
        Assert.Single(all, r => r.Summary == "SSS sorusu eklendi" && r.Subject == question);
        Assert.DoesNotContain(all, r => r.Subject == placed.Number && r.Summary == "Sipariş: İptal edildi");
        Assert.Single(all, r => r.Subject == placed.Number && r.Summary == "Sipariş: Üretimde");
    }

    [Fact]
    public async Task Quiet_period_suppresses_the_same_event_but_not_a_different_subject()
    {
        var log = LogOf(_factory);
        var id = Unique();
        Task Write(string subject, TimeSpan? quiet) => log.WriteAsync(new ActivityEntry(ActivityCategory.System, ActivityLevel.Warning, "Tekrarlanan uyarı")
        {
            Subject = subject,
            QuietFor = quiet,
        });

        await Write("a-" + id, TimeSpan.FromHours(1));
        await Write("a-" + id, TimeSpan.FromHours(1));
        await Write("b-" + id, TimeSpan.FromHours(1));
        await Write("c-" + id, null);
        await Write("c-" + id, null);

        var records = await FindAsync(_factory, id);
        Assert.Equal(["a-" + id, "b-" + id, "c-" + id, "c-" + id], records.OrderBy(r => r.Id).Select(r => r.Subject));
    }

    [Fact]
    public async Task Long_and_unusual_text_is_stored_without_failing()
    {
        var log = LogOf(_factory);
        var id = Unique();

        await log.WriteAsync(new ActivityEntry(ActivityCategory.System, ActivityLevel.Info, new string('ö', 500))
        {
            Subject = id + new string('ş', 500),
            Changes = [new ActivityChange("Alan", "İ'ı \"tırnak\" <etiket>", "ğüşiöç")],
        });

        var record = Assert.Single(await FindAsync(_factory, id));
        Assert.True(record.Summary.Length <= 300);
        Assert.True(record.Subject!.Length <= 200);
        Assert.Equal(new ActivityChange("Alan", "İ'ı \"tırnak\" <etiket>", "ğüşiöç"), Assert.Single(record.Changes));
    }

    // ---- Yardımcılar

    private static string Unique() => Guid.NewGuid().ToString("N")[..8];

    private async Task<string> ProductVersionAsync(int productId)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        return (await scope.ServiceProvider.GetRequiredService<IProductAdminService>().GetAsync(productId))!.Version;
    }

    private async Task<int> FaqIdAsync(string questionTr)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var items = await scope.ServiceProvider.GetRequiredService<ISiteContentService>().ListFaqForAdminAsync();
        return items.Single(i => string.Equals(i.QuestionTr, questionTr, StringComparison.Ordinal)).Id;
    }

    /// <summary>Yeni bir kategori açar; (eski kategorinin TR adı, yeni kategorinin kimliği, yeni kategorinin TR adı) döner.</summary>
    private async Task<(string OldName, int NewId, string NewName)> NewCategoryAsync(int currentCategoryId, string suffix)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var oldName = (await db.Categories.AsNoTracking().SingleAsync(c => c.Id == currentCategoryId)).Name.Tr;
        var category = Category.Create(
            new LocalizedText("Toys " + suffix, "Oyuncak " + suffix),
            new LocalizedText("toys-" + suffix, "oyuncak-" + suffix),
            0,
            true);
        db.Categories.Add(category);
        await db.SaveChangesAsync();
        return (oldName, category.Id, category.Name.Tr);
    }

    /// <summary>Ürün bilgi formunu, açıklamaları tarayıcı gibi \r\n satır sonlarıyla ve başka hiçbir değişiklik olmadan gönderir.</summary>
    private async Task<HttpResponseMessage> SaveDetailsAsync(HttpClient admin, StorefrontSeed.Seed seed, int categoryId)
    {
        var token = await Forms.GetAntiforgeryTokenAsync(admin, $"/admin/products/edit/{seed.ProductId}");
        return await PostAsync(admin, $"/admin/products/details/{seed.ProductId}", token, new()
        {
            ["Version"] = await ProductVersionAsync(seed.ProductId),
            ["CategoryId"] = categoryId.ToString(CultureInfo.InvariantCulture),
            ["NameTr"] = seed.NameTr,
            ["NameEn"] = seed.NameEn,
            ["SlugTr"] = seed.SlugTr,
            ["SlugEn"] = seed.SlugEn,
            ["DescriptionTr"] = "Geniş.\r\nİçi astarlı.",
            ["DescriptionEn"] = "Roomy.\r\nLined inside.",
            ["ProductionDaysMin"] = "5",
            ["ProductionDaysMax"] = "7",
            ["SortOrder"] = "0",
            ["IsFeatured"] = "false",
        });
    }
}

/// <summary>Saklama süresi ve bakım işinin kendi kaydı. Kendi veritabanı vardır: "boş çalışma" başka testlerin verisinden etkilenmesin.</summary>
public sealed class ActivityRetentionTests : IClassFixture<PaymentSiteFactory>
{
    private readonly PaymentSiteFactory _factory;

    public ActivityRetentionTests(PaymentSiteFactory factory)
    {
        _factory = factory;
        _factory.Gateway.Reset();
    }

    [Fact]
    public async Task Maintenance_deletes_records_older_than_a_year_and_keeps_newer_ones()
    {
        var id = Guid.NewGuid().ToString("N")[..8];
        var now = TimeProvider.System.GetUtcNow();
        foreach (var subject in new[] { "eski-" + id, "yeni-" + id })
        {
            await LogOf(_factory).WriteAsync(new ActivityEntry(ActivityCategory.System, ActivityLevel.Info, "Eski kayıt denemesi") { Subject = subject });
        }

        await SetTimeAsync(_factory, "eski-" + id, now.AddDays(-366));
        await SetTimeAsync(_factory, "yeni-" + id, now.AddDays(-364));

        await RunJobAsync();

        Assert.Empty(await FindAsync(_factory, "eski-" + id));
        Assert.Single(await FindAsync(_factory, "yeni-" + id));
        var run = Assert.Single(await FindAsync(_factory, null, ActivityCategory.System), r => r.Summary == "Bakım işi çalıştı");
        Assert.Equal("Sistem", run.Actor);
        Assert.Contains(new ActivityChange("Silinen eski kayıt", null, "1"), run.Changes);
    }

    [Fact]
    public async Task Idle_maintenance_runs_leave_a_single_record_per_day()
    {
        await RunJobAsync();
        await RunJobAsync();

        var idle = (await FindAsync(_factory, null, ActivityCategory.System)).Where(r => r.Summary.StartsWith("Bakım işi çalışıyor", StringComparison.Ordinal));
        var record = Assert.Single(idle);
        Assert.Equal(ActivityLevel.Info, record.Level);
        Assert.Empty(record.Changes);
    }

    private async Task RunJobAsync()
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "/jobs/maintenance");
        request.Headers.Add("X-Job-Key", SiteFactory.JobKey);
        using var response = await _factory.CreateBrowser().SendAsync(request);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }
}
