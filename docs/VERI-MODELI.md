# Veri Modeli Taslağı (Faz 0, onay bekliyor)

Durum: **ONAYLANDI (2026-12-09)**, 6 karar dahil. Faz 1'de (katalog) ve Faz 2'de (sepet, sipariş, ödeme) koda dökülecek. Değişiklik gerekirse kullanıcıya danışılır.
Tarih: 2026-12-09

## Genel ilkeler

- **Anahtarlar:** Katalog ve siparişte `int` identity. Sıralı id'ler asla müşteriye açık URL'de kullanılmaz: ürünlerde slug, siparişte sipariş numarası + gizli erişim anahtarı. Sepette `Guid` (cookie'de taşınır).
- **İki dil sabit (EN/TR):** Çevrilen her alan `LocalizedText` değer nesnesiyle tutulur ve tabloda iki kolon olur (`Name_En`, `Name_Tr`). Ayrı çeviri tablosu yok (aşağıda karar 2).
- **Para:** Her fiyat para birimi başına ayrı satırda (`Currency`, `Amount decimal(18,2)`). Kur dönüşümü yok.
- **Silme yok, arşiv var:** Ürünler silinmez, `Archived` durumuna alınır; eski siparişler bozulmaz.
- **Sipariş anlık görüntü (snapshot) tutar:** Ürün adı, seçenekler, fiyat ve görsel sipariş anında kopyalanır. Ürün sonradan değişse de sipariş değişmez.
- **Eşzamanlılık:** Ürün ve siparişte `RowVersion`. Admin iki sekmede aynı ürünü düzenlerse ikinci kayıt reddedilir.
- **Zaman:** Tüm zamanlar UTC (`DateTimeOffset`), `TimeProvider` ile.

## Şema

```mermaid
erDiagram
    Category ||--o{ Product : contains
    Product ||--o{ ProductImage : has
    Product ||--|{ ProductPrice : "priced in"
    Product ||--o{ OptionGroup : has
    OptionGroup ||--|{ OptionValue : has
    OptionValue ||--o{ OptionValuePrice : "adds"

    Cart ||--o{ CartItem : has
    CartItem }o--|| Product : refers

    Order ||--|{ OrderLine : has
    Order ||--o{ Payment : "paid by"
    Order ||--o{ OrderStatusChange : history
    OrderLine }o--o| Product : "was"

    ShippingZone ||--|{ ShippingRate : "costs"

    Category {
        int Id
        LocalizedText Name
        LocalizedText Slug
        int SortOrder
        bool IsVisible
    }
    Product {
        int Id
        int CategoryId
        LocalizedText Name
        LocalizedText Slug
        LocalizedText Description
        LocalizedText CareNotes
        ProductStatus Status "Draft | Published | Archived"
        int ProductionDaysMin
        int ProductionDaysMax
        bool IsFeatured
        int SortOrder
        rowversion RowVersion
    }
    ProductImage {
        int Id
        int ProductId
        string PublicId "Cloudinary"
        int Width
        int Height
        LocalizedText Alt "opsiyonel"
        int SortOrder
    }
    ProductPrice {
        int ProductId
        Currency Currency
        decimal Amount
        decimal CompareAtAmount "opsiyonel, indirim gösterimi"
    }
    OptionGroup {
        int Id
        int ProductId
        LocalizedText Name "Renk, Beden, Hediye anahtarlık"
        OptionDisplay Display "Dropdown | Swatch | Buttons"
        bool IsRequired
        int SortOrder
    }
    OptionValue {
        int Id
        int OptionGroupId
        LocalizedText Label
        string SwatchHex "opsiyonel"
        int SortOrder
        bool IsAvailable
    }
    OptionValuePrice {
        int OptionValueId
        Currency Currency
        decimal Adjustment "+ fiyat farkı, 0 olabilir"
    }
    Cart {
        guid Id
        datetime UpdatedAt
    }
    CartItem {
        int Id
        guid CartId
        int ProductId
        string OptionValueIds "seçilen değerler"
        int Quantity
    }
    Order {
        int Id
        string Number "CS-2612-0042"
        string AccessTokenHash
        OrderStatus Status
        Currency Currency
        string Culture "en | tr"
        string Email
        Address ShippingAddress
        decimal Subtotal
        decimal ShippingTotal
        decimal Total
        string CustomerNote
        string Carrier
        string TrackingNumber
        int CustomerId "null; ileride üyelik"
        rowversion RowVersion
    }
    OrderLine {
        int Id
        int OrderId
        int ProductId "null olabilir"
        string ProductName "snapshot"
        string OptionsText "snapshot"
        string ImagePublicId "snapshot"
        decimal UnitPrice
        int Quantity
        int ProductionDaysMax "snapshot"
    }
    Payment {
        int Id
        int OrderId
        string Provider "iyzico"
        string ConversationId
        string ProviderPaymentId
        PaymentStatus Status
        decimal Amount
        Currency Currency
    }
    OrderStatusChange {
        int Id
        int OrderId
        OrderStatus From
        OrderStatus To
        datetime At
        string Note
    }
    ShippingZone {
        int Id
        string Name "Türkiye, Avrupa, ABD-Kanada, Dünya"
        string CountryCodes "ISO-3166 listesi; boşsa diğer tüm ülkeler"
    }
    ShippingRate {
        int ShippingZoneId
        Currency Currency
        decimal Amount
        decimal FreeAbove "opsiyonel"
    }
```

## Akışlar

**Fiyat hesabı (sepette ve siparişte aynı servis):**
`birim fiyat = ProductPrice[para birimi] + seçilen her OptionValuePrice[para birimi]`, `satır = birim × adet`.
Sepette fiyat saklanmaz; her gösterimde güncel fiyatla yeniden hesaplanır. Fiyat sadece sipariş oluşturulurken kopyalanır.

**Sipariş durumu:**
`PendingPayment → Paid → InProduction → Shipped → Delivered`; ayrıca `Cancelled`, `Refunded`.
Geçişler domain'de tanımlı (ör. `Shipped`'ten `Paid`'e dönülemez) ve her geçiş `OrderStatusChange` olarak kaydedilir.

**Misafir sipariş takibi:**
Sipariş e-postasında `/{culture}/orders/{Number}?key={token}` bağlantısı olur. Veritabanında token'ın sadece hash'i tutulur; sipariş numarasını bilen biri tek başına siparişi göremez.

**Ödeme:**
Her deneme ayrı bir `Payment` satırıdır. iyzico'dan dönen sonuç sunucuda iyzico'ya tekrar sorularak doğrulanır, tutar ve para birimi siparişle karşılaştırılır. Ancak bundan sonra sipariş `Paid` olur. Aynı bildirim iki kez gelirse ikinci işlenmez (idempotency).

## Onay bekleyen kararlar

1. **Seçenek modeli: "seçenek + fiyat farkı" (önerilen), kombinasyon varyantları değil.**
   Shopify'daki gibi her renk × beden kombinasyonunun ayrı bir varyant olduğu model, ürün stoklu satılsaydı gerekirdi. Burada ürünler siparişe göre üretiliyor ve stok takibi yok. Bu yüzden her seçenek grubu (Renk, Beden, Hediye) bağımsızdır, her değerin para birimi başına bir fiyat farkı olabilir.
   Bu model "istediğin renkte sipariş ver" ve "çantanın yanında hediye anahtarlık seç" senaryolarını doğrudan karşılıyor. Satıcı açısından da çok daha basit: 6 renk × 3 beden için 18 varyant değil, 9 değer girer.
2. **Çeviriler tabloda iki kolon (`_En`, `_Tr`), ayrı çeviri tablosu değil.**
   Diller sabit ve iki tane. Sorgular basit kalıyor, admin formu tek ekran oluyor, "çevirisi eksik ürün yayınlanamaz" kuralı kolayca uygulanıyor. Üçüncü bir dil eklemek bir migration gerektirir. Bunu kabul edilebilir buluyorum.
3. **Ürün yayınlanabilmesi için üç para biriminde de fiyatı ve iki dilde de adı/slug'ı girilmiş olmalı.**
   Yarım bilgiyle yayınlanan ürün, bir para biriminde "fiyat yok" hatasına yol açar. Admin taslak olarak kaydedebilir, ama eksik bilgiyle yayınlayamaz.
4. **Her ürün tek bir kategoride.** "Çantalar", "Giyim", "Amigurumi", "Aksesuar" gibi. Çoklu kategori veya etiket gerekirse sonra eklenir; şimdilik gereksiz karmaşa.
5. **Sepet veritabanında, cookie'de sadece sepet kimliği.** Ziyaretçi tarayıcıyı kapatıp açsa da sepeti durur. Terk edilmiş sepetler, cron ile çağrılan bir endpoint tarafından 30 günde bir temizlenir.
6. **Kargo bölge bazlı (geçici).** Türkiye, Avrupa, ABD-Kanada ve dünyanın geri kalanı; her bölge için para birimi başına sabit ücret ve opsiyonel "şu tutarın üstü ücretsiz" sınırı. Satıcıdan kargo bilgisi gelince bu kısım netleşecek. Model, ağırlığa göre ücret gibi daha karmaşık kurallara genişletilebilir.

## Bilerek dışarıda bırakılanlar (sonraki fazlar)

Müşteri üyeliği (`Order.CustomerId` hazır) · stok takibi · kupon/kampanya · yorumlar · özel sipariş talep akışı · e-fatura entegrasyonu · çoklu admin rolleri.
