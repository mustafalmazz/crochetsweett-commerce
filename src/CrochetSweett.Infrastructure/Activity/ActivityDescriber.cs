using System.Globalization;
using CrochetSweett.Application.Activity;
using CrochetSweett.Application.Notifications;
using CrochetSweett.Domain.Catalog;
using CrochetSweett.Domain.Common;
using CrochetSweett.Domain.Content;
using CrochetSweett.Domain.Engagement;
using CrochetSweett.Domain.Ordering;
using CrochetSweett.Domain.Shopping;
using CrochetSweett.Infrastructure.Email;
using CrochetSweett.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;

namespace CrochetSweett.Infrastructure.Activity;

internal sealed record DescribedActivity(ActivityEntry Entry, string? SubjectType, int? SubjectId);

/// <summary>Kayıtta numara yerine ad görünsün diye önceden okunan adlar (kategori, yorumun ürünü).</summary>
internal sealed record ActivityNames(IReadOnlyDictionary<int, string> Categories, IReadOnlyDictionary<int, string> Products)
{
    public static ActivityNames None { get; } = new(new Dictionary<int, string>(), new Dictionary<int, string>());
}

/// <summary>
/// EF'in izlediği değişiklikleri satıcının okuyacağı Türkçe kayda çevirir. Alt kayıtlar (fiyat, görsel, seçenek, kargo ücreti)
/// sahibinin tek satırında toplanır. Sadece burada adı geçen alanlar yazılır: yeni bir alan kendiliğinden kayda girmez, böylece
/// müşterinin adı, adresi, e-postası, mesajı ve gizli anahtarlar yanlışlıkla kaydedilemez.
/// </summary>
internal static class ActivityDescriber
{
    private const int ValueMaxLength = 160;
    private const int MaxChanges = 60;
    private static readonly CultureInfo Tr = CultureInfo.GetCultureInfo("tr-TR");

    public static IReadOnlyList<DescribedActivity> Describe(IReadOnlyList<EntityEntry> entries, ActivityNames names)
    {
        var groups = new Dictionary<object, Group>(ReferenceEqualityComparer.Instance);
        var order = new List<Group>();

        foreach (var entry in entries)
        {
            if (entry.State is not (EntityState.Added or EntityState.Modified or EntityState.Deleted))
            {
                continue;
            }

            var root = RootOf(entry, entries);
            if (root is null)
            {
                continue;
            }

            if (!groups.TryGetValue(root.Entity, out var group))
            {
                group = new Group(root);
                groups.Add(root.Entity, group);
                order.Add(group);
            }

            group.Changes.AddRange(ChangesOf(entry, entries, names));
        }

        return [.. order.Select(g => ToActivity(g, entries, names)).OfType<DescribedActivity>()];
    }

    /// <summary>Kaydın anlatılacağı sahip; ilgilenilmeyen türlerde null.</summary>
    private static EntityEntry? RootOf(EntityEntry entry, IReadOnlyList<EntityEntry> all) => entry.Entity switch
    {
        Product or Category or Order or Payment or ShippingZone or SiteProfile or LegalDocument or FaqItem or HomeSlide
            or ContactMessage or CustomRequest or ProductReview or OutboxEmail => entry,
        ProductPrice or ProductRegionPrice or ProductImage or OptionGroup or OptionValue or OptionValuePrice or ShippingRate => EntityRoots.Find(entry, all),
        _ => null,
    };

    private static DescribedActivity? ToActivity(Group group, IReadOnlyList<EntityEntry> all, ActivityNames names)
    {
        var state = group.Root.State;
        var changes = group.Changes.Take(MaxChanges).ToList();

        switch (group.Root.Entity)
        {
            case Payment payment:
                return PaymentRow(payment, group.Root, state, changes, all);
            case OutboxEmail email:
                return EmailRow(email, group.Root, state);
        }

        if (state is EntityState.Modified or EntityState.Unchanged && changes.Count == 0)
        {
            return null; // sadece UpdatedAt ya da kaydetmediğimiz bir alan değişti
        }

        return group.Root.Entity switch
        {
            Product p => Row(ActivityCategory.Catalog, Verb("Ürün", state), Name(p.Name), "Product", p.Id),
            Category c => Row(ActivityCategory.Catalog, Verb("Kategori", state), Name(c.Name), "Category", c.Id),
            ShippingZone z => Row(ActivityCategory.Shipping, Verb("Kargo bölgesi", state), z.Name, "ShippingZone", z.Id),
            SiteProfile s => Row(ActivityCategory.Content, "Site içeriği güncellendi", null, "SiteProfile", s.Id),
            LegalDocument d => Row(ActivityCategory.Content, Verb("Yasal metin", state), LegalName(d.Kind), "LegalDocument", d.Id),
            FaqItem f => Row(ActivityCategory.Content, Verb("SSS sorusu", state), Name(f.Question), "FaqItem", f.Id),
            HomeSlide h => Row(ActivityCategory.Content, Verb("Vitrin görseli", state), Name(h.Title), "HomeSlide", h.Id),
            Order o => Row(
                ActivityCategory.Order,
                state == EntityState.Added ? "Yeni sipariş oluşturuldu" : StatusChanged(group.Root) ? $"Sipariş: {Text(o.Status)}" : "Sipariş güncellendi",
                o.Number,
                "Order",
                o.Id),
            ContactMessage m => Row(ActivityCategory.Customer, MessageSummary(m, state), m.OrderNumber, "ContactMessage", m.Id),
            CustomRequest r => Row(
                ActivityCategory.Customer,
                state == EntityState.Added ? "Yeni özel sipariş talebi geldi" : Verb("Özel sipariş talebi", state),
                r.Number,
                "CustomRequest",
                r.Id),
            ProductReview r => Row(
                ActivityCategory.Customer,
                state == EntityState.Added ? "Yeni yorum geldi" : StatusChanged(group.Root) ? $"Yorum: {Text(r.Status)}" : Verb("Yorum", state),
                names.Products.GetValueOrDefault(r.ProductId),
                "ProductReview",
                r.Id),
            _ => null,
        };

        DescribedActivity Row(ActivityCategory category, string summary, string? subject, string type, int id) => new(
            new ActivityEntry(category, ActivityLevel.Info, summary) { Subject = subject, Changes = changes },
            type,
            state == EntityState.Added || id <= 0 ? null : id);
    }

    private static string MessageSummary(ContactMessage message, EntityState state) => state switch
    {
        EntityState.Added => "Yeni mesaj geldi",
        EntityState.Deleted => "Mesaj silindi",
        _ => message.HandledAt is null ? "Mesaj yeniden açıldı" : "Mesaj yanıtlandı olarak işaretlendi",
    };

    private static DescribedActivity? PaymentRow(Payment payment, EntityEntry entry, EntityState state, List<ActivityChange> changes, IReadOnlyList<EntityEntry> all)
    {
        if (state != EntityState.Added && !StatusChanged(entry))
        {
            return null; // sağlayıcı token'ının kaydı gibi ara adımlar
        }

        var (summary, level) = payment.Status switch
        {
            PaymentStatus.Succeeded => ("Ödeme alındı", ActivityLevel.Info),
            PaymentStatus.Failed => ("Ödeme başarısız oldu", ActivityLevel.Warning),
            _ => ("Ödeme başlatıldı", ActivityLevel.Info),
        };
        var order = EntityRoots.Principal<Order>(entry, all);
        return new DescribedActivity(
            new ActivityEntry(ActivityCategory.Payment, level, summary) { Subject = order?.Number, Changes = changes },
            "Order",
            order is { Id: > 0 } ? order.Id : null);
    }

    private static DescribedActivity? EmailRow(OutboxEmail email, EntityEntry entry, EntityState state)
    {
        if (state != EntityState.Modified || !StatusChanged(entry))
        {
            return null;
        }

        var (summary, level) = email.Status switch
        {
            OutboxStatus.Sent => ("E-posta gönderildi", ActivityLevel.Info),
            OutboxStatus.Failed => ("E-posta gönderilemedi", ActivityLevel.Warning),
            OutboxStatus.Pending => ("E-posta yeniden kuyruğa alındı", ActivityLevel.Info),
            _ => ("E-posta atlandı", ActivityLevel.Info),
        };
        return new DescribedActivity(
            new ActivityEntry(ActivityCategory.Email, level, summary)
            {
                Subject = EmailName(email.Kind),
                // Gönderim, müşterinin isteğinin ardından kendiliğinden olur; yeniden denemeyi ise satıcı başlatır.
                Actor = email.Status == OutboxStatus.Pending ? null : SystemActivityActor.SystemName,
            },
            "Email",
            null);
    }

    private static List<ActivityChange> ChangesOf(EntityEntry entry, IReadOnlyList<EntityEntry> all, ActivityNames names)
    {
        var fields = new FieldReader(entry);
        switch (entry.Entity)
        {
            case Product:
                return fields
                    .Localized(nameof(Product.Name), "Ad")
                    .Localized(nameof(Product.Slug), "Adres")
                    .LocalizedLong(nameof(Product.Description), "Açıklama")
                    .LocalizedLong(nameof(Product.CareNotes), "Bakım notu")
                    .LocalizedLong(nameof(Product.SizeInfo), "Ölçüler ve malzeme")
                    .Value(nameof(Product.Status), "Durum")
                    .Value(nameof(Product.CategoryId), "Kategori", id => id is int key ? names.Categories.GetValueOrDefault(key, $"#{key}") : null)
                    .Value(nameof(Product.ProductionDaysMin), "Üretim süresi, en az (gün)")
                    .Value(nameof(Product.ProductionDaysMax), "Üretim süresi, en çok (gün)")
                    .Value(nameof(Product.CraftHours), "El emeği (saat)")
                    .Value(nameof(Product.IsFeatured), "Seçtiklerimiz")
                    .List;

            case ProductPrice price:
                return fields
                    .Value(nameof(ProductPrice.Amount), $"Fiyat ({price.Currency})")
                    .Value(nameof(ProductPrice.CompareAtAmount), $"Eski fiyat ({price.Currency})")
                    .List;

            case ProductRegionPrice region:
                return fields.Value(nameof(ProductRegionPrice.Amount), $"Bölgeye özel fiyat ({region.Currency})").List;

            case ShippingZone:
                return fields.Value(nameof(ShippingZone.PricePercent), "Fiyat farkı (%)").List;

            case ProductImage when entry.State == EntityState.Added:
                return [new ActivityChange("Fotoğraf", null, "eklendi")];

            case ProductImage when entry.State == EntityState.Deleted:
                return [new ActivityChange("Fotoğraf", "silindi", null)];

            case ProductImage:
                return fields.Value(nameof(ProductImage.SortOrder), "Fotoğraf sırası").List;

            case OptionGroup:
                return fields
                    .Localized(nameof(OptionGroup.Name), "Seçenek grubu")
                    .Value(nameof(OptionGroup.IsRequired), "Seçenek zorunlu")
                    .List;

            case OptionValue value:
                return fields
                    .Localized(nameof(OptionValue.Label), "Seçenek")
                    .Value(nameof(OptionValue.SwatchHex), $"Renk kodu ({Name(value.Label)})")
                    .Value(nameof(OptionValue.IsAvailable), $"Satışta ({Name(value.Label)})")
                    .List;

            case OptionValuePrice price:
                var option = EntityRoots.Principal<OptionValue>(entry, all);
                return fields.Value(nameof(OptionValuePrice.Amount), $"Seçenek farkı ({(option is null ? null : Name(option.Label) + ", ")}{price.Currency})").List;

            case Category:
                return fields
                    .Localized(nameof(Category.Name), "Ad")
                    .Localized(nameof(Category.Slug), "Adres")
                    .Value(nameof(Category.IsVisible), "Görünür")
                    .Value(nameof(Category.SortOrder), "Sıra")
                    .List;

            case ShippingRate rate:
                return fields
                    .Value(nameof(ShippingRate.Amount), $"Ücret ({rate.Currency})")
                    .Value(nameof(ShippingRate.FreeAbove), $"Ücretsiz kargo sınırı ({rate.Currency})")
                    .List;

            case Order order:
                return fields
                    .Value(nameof(Order.Status), "Durum")
                    .Value(nameof(Order.Total), $"Toplam ({order.Currency})")
                    .Value(nameof(Order.Carrier), "Kargo firması")
                    .Value(nameof(Order.TrackingNumber), "Takip numarası")
                    .List;

            case Payment payment:
                return fields
                    .Value(nameof(Payment.Status), "Durum")
                    .Value(nameof(Payment.Amount), $"Tutar ({payment.Currency})")
                    .Value(nameof(Payment.ProviderPaymentId), "iyzico ödeme no")
                    .List;

            case LegalDocument:
                return fields
                    .Long(nameof(LegalDocument.BodyTr), "Türkçe metin")
                    .Long(nameof(LegalDocument.BodyEn), "İngilizce metin")
                    .List;

            case SiteProfile:
                return fields
                    .Long(nameof(SiteProfile.AboutTr), "Hakkımızda (TR)")
                    .Long(nameof(SiteProfile.AboutEn), "Hakkımızda (EN)")
                    .Long(nameof(SiteProfile.AboutImagePublicId), "Hakkımızda fotoğrafı")
                    .Value(nameof(SiteProfile.WhatsAppNumber), "WhatsApp")
                    .Value(nameof(SiteProfile.ContactEmail), "İletişim e-postası")
                    .Value(nameof(SiteProfile.InstagramHandle), "Instagram")
                    .List;

            case FaqItem:
                return fields
                    .Localized(nameof(FaqItem.Question), "Soru")
                    .LocalizedLong(nameof(FaqItem.Answer), "Cevap")
                    .Value(nameof(FaqItem.SortOrder), "Sıra")
                    .List;

            case HomeSlide:
                return fields
                    .Localized(nameof(HomeSlide.Title), "Başlık")
                    .Localized(nameof(HomeSlide.Text), "Metin")
                    .Localized(nameof(HomeSlide.ButtonLabel), "Düğme")
                    .Long(nameof(HomeSlide.ImagePublicId), "Fotoğraf")
                    .Value(nameof(HomeSlide.IsActive), "Yayında")
                    .Value(nameof(HomeSlide.SortOrder), "Sıra")
                    .List;

            case ContactMessage when entry.State == EntityState.Modified:
                return fields.Filled(nameof(ContactMessage.HandledAt), "Yanıtlandı").List;

            case CustomRequest request:
                return fields
                    .Value(nameof(CustomRequest.Status), "Durum")
                    .Value(nameof(CustomRequest.QuoteAmount), request.QuoteCurrency is { } currency ? $"Teklif ({currency})" : "Teklif")
                    .Value(nameof(CustomRequest.QuoteProductionDays), "Teklif süresi (gün)")
                    .Value(nameof(CustomRequest.IsQuotePaid), "Teklif ödendi")
                    .Long(nameof(CustomRequest.SellerNote), "Satıcı notu")
                    .List;

            case ProductReview:
                return fields
                    .Value(nameof(ProductReview.Rating), "Puan")
                    .Value(nameof(ProductReview.Status), "Durum")
                    .Long(nameof(ProductReview.SellerReply), "Satıcı cevabı")
                    .List;

            default:
                return [];
        }
    }

    private static bool StatusChanged(EntityEntry entry)
    {
        var status = entry.Property("Status");
        return entry.State == EntityState.Modified && !Equals(status.OriginalValue, status.CurrentValue);
    }

    private static string Verb(string noun, EntityState state) => state switch
    {
        EntityState.Added => noun + " eklendi",
        EntityState.Deleted => noun + " silindi",
        _ => noun + " güncellendi",
    };

    private static string Name(LocalizedText text) => text.Tr.Length > 0 ? text.Tr : text.En;

    internal static string? Text(object? value) => value switch
    {
        null => null,
        string s => s.Length == 0 ? null : s.Length <= ValueMaxLength ? s : s[..(ValueMaxLength - 1)] + "…",
        bool b => b ? "Evet" : "Hayır",
        decimal d => d.ToString("N2", Tr),
        ProductStatus.Draft => "Taslak",
        ProductStatus.Published => "Yayında",
        ProductStatus.Archived => "Arşivde",
        OrderStatus.PendingPayment => "Ödeme bekleniyor",
        OrderStatus.Paid => "Ödendi",
        OrderStatus.InProduction => "Üretimde",
        OrderStatus.Shipped => "Kargoda",
        OrderStatus.Delivered => "Teslim edildi",
        OrderStatus.Cancelled => "İptal edildi",
        OrderStatus.Refunded => "İade edildi",
        PaymentStatus.Pending => "Bekliyor",
        PaymentStatus.Succeeded => "Başarılı",
        PaymentStatus.Failed => "Başarısız",
        CustomRequestStatus.New => "Yeni",
        CustomRequestStatus.InDiscussion => "Görüşülüyor",
        CustomRequestStatus.Accepted => "Anlaşıldı",
        CustomRequestStatus.Closed => "Kapandı",
        ReviewStatus.Pending => "Onay bekliyor",
        ReviewStatus.Approved => "Yayınlandı",
        ReviewStatus.Rejected => "Reddedildi",
        IFormattable f => f.ToString(null, Tr),
        _ => value.ToString(),
    };

    private static string LegalName(LegalDocumentKind kind) => kind switch
    {
        LegalDocumentKind.PreInformation => "Ön bilgilendirme formu",
        LegalDocumentKind.DistanceSales => "Mesafeli satış sözleşmesi",
        LegalDocumentKind.Returns => "İade ve değişim",
        LegalDocumentKind.Privacy => "KVKK aydınlatma metni",
        LegalDocumentKind.Cookies => "Çerez politikası",
        _ => kind.ToString(),
    };

    private static string EmailName(EmailKind kind) => kind switch
    {
        EmailKind.OrderConfirmed => "Müşteriye: sipariş onayı",
        EmailKind.OrderInProduction => "Müşteriye: hazırlanıyor",
        EmailKind.OrderShipped => "Müşteriye: kargoya verildi",
        EmailKind.CustomQuoteReady => "Müşteriye: özel sipariş teklifi",
        EmailKind.SellerNewOrder => "Satıcıya: yeni sipariş",
        EmailKind.SellerNewMessage => "Satıcıya: yeni mesaj",
        EmailKind.SellerNewCustomRequest => "Satıcıya: yeni özel sipariş talebi",
        EmailKind.SellerNewReview => "Satıcıya: yeni yorum",
        _ => kind.ToString(),
    };

    private sealed class Group(EntityEntry root)
    {
        public EntityEntry Root { get; } = root;

        public List<ActivityChange> Changes { get; } = [];
    }

    /// <summary>Adı verilen alanların eski ve yeni değerini toplar; değişmeyeni ve boş kalanı atlar.</summary>
    private sealed class FieldReader(EntityEntry entry)
    {
        public List<ActivityChange> List { get; } = [];

        public FieldReader Value(string property, string label, Func<object?, string?>? format = null)
        {
            var field = entry.Property(property);
            format ??= Text;
            Add(label, format(field.OriginalValue), format(field.CurrentValue));
            return this;
        }

        /// <summary>Değerin kendisi değil, dolu olup olmadığı (ör. yanıtlanma zamanı → Evet/Hayır).</summary>
        public FieldReader Filled(string property, string label)
        {
            var field = entry.Property(property);
            Add(label, Text(field.OriginalValue is not null), Text(field.CurrentValue is not null));
            return this;
        }

        /// <summary>Uzun metin: içeriği değil, değiştiği yazılır.</summary>
        public FieldReader Long(string property, string label)
        {
            var field = entry.Property(property);
            AddLong(label, field.OriginalValue as string, field.CurrentValue as string);
            return this;
        }

        public FieldReader Localized(string property, string label)
        {
            var text = entry.ComplexProperty(property);
            foreach (var (name, language) in Languages)
            {
                var field = text.Property(name);
                Add($"{label} ({language})", Text(field.OriginalValue), Text(field.CurrentValue));
            }

            return this;
        }

        public FieldReader LocalizedLong(string property, string label)
        {
            var text = entry.ComplexProperty(property);
            foreach (var (name, language) in Languages)
            {
                var field = text.Property(name);
                AddLong($"{label} ({language})", field.OriginalValue as string, field.CurrentValue as string);
            }

            return this;
        }

        private static (string Property, string Language)[] Languages => [(nameof(LocalizedText.Tr), "TR"), (nameof(LocalizedText.En), "EN")];

        private void Add(string label, string? old, string? current)
        {
            (old, current) = ForState(old, current);
            if (!string.Equals(old, current, StringComparison.Ordinal))
            {
                List.Add(new ActivityChange(label, old, current));
            }
        }

        private void AddLong(string label, string? old, string? current)
        {
            (old, current) = ForState(old, current);
            if (string.Equals(Lines(old), Lines(current), StringComparison.Ordinal))
            {
                return;
            }

            List.Add(string.IsNullOrEmpty(current)
                ? new ActivityChange(label, "silindi", null)
                : new ActivityChange(label, null, string.IsNullOrEmpty(old) ? "eklendi" : "değişti"));
        }

        /// <summary>Tarayıcı satır sonlarını \r\n gönderir; sadece bu fark "değişti" sayılmaz.</summary>
        private static string Lines(string? text) => (text ?? string.Empty).ReplaceLineEndings("\n");

        private (string? Old, string? Current) ForState(string? old, string? current) =>
            (entry.State == EntityState.Added ? null : old, entry.State == EntityState.Deleted ? null : current);
    }
}
