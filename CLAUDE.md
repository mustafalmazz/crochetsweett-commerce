# CrochetSweett

El yapımı tığ işi ürünler için e-ticaret sitesi (TR/EN, TL/USD/EUR, yurt dışına satış).

## Önce oku
- **docs/HAFIZA.md**: gereksinimler, kararlar, açık konular, ilerleme. Oturum başında oku. Önemli bir karar ya da ilerleme olduğunda güncelle; ilerleme günlüğüne tarihli bir satır ekle.
- Bir karar HAFIZA.md'de yazılıysa yeniden tartışma. Değişmesi gerekiyorsa kullanıcıya danış.

## Teknoloji
.NET 10 · ASP.NET Core MVC · htmx · Alpine.js (CSP build) · kendi CSS tasarım sistemi · EF Core + SQL Server · Cloudinary · iyzico · Windows paylaşımlı hosting

## Yapı
`src/`: Domain → Application → Infrastructure → Web (bağımlılık sadece bu yönde; `LayerDependencyTests` denetler). `tests/`: UnitTests, IntegrationTests (gerçek SQL Server; yerelde LocalDB, CI'da konteyner).
Vitrin rotaları `/{culture}/...` (en|tr); admin `/admin/...` (her zaman TR, `AdminControllerBase`'den türer).

## Komutlar
- Derle/test: `dotnet build` · `dotnet test` (uyarılar hata sayılır)
- Migration: `dotnet ef migrations add <Ad> --project src/CrochetSweett.Infrastructure --startup-project src/CrochetSweett.Web --output-dir Persistence/Migrations`
- Gizli ayarlar: `dotnet user-secrets set "Admin:Email" "..." --project src/CrochetSweett.Web`

## Değişmez kurallar
- Gizli bilgiler (API anahtarları, şifreler, canlı connection string) repoya girmez; geliştirmede `dotnet user-secrets`.
- Kart bilgisi uygulamaya hiç gelmez; ödeme iyzico'nun sayfasında alınır, sonuç sunucu tarafında iyzico'dan tekrar doğrulanır.
- Sürekli çalışan arka plan servisi yazma (hosting uygulamayı uyutabilir). Zamanlanmış işler endpoint + hosting cron'u.
- Görseller sadece `IImageService` üzerinden; DB'de tam URL değil Cloudinary public_id saklanır.
- Vitrin metinleri TR ve EN resx dosyalarından gelir (`@T["Key"]`); iki dosyada aynı anahtarlar (test denetler). Admin metinleri doğrudan Türkçe.
- Fiyatlar `Money` (tutar + para birimi). Yurt dışı fiyatı USD, Türkiye fiyatı TL girilir (TL boşsa TCMB kuruyla hesaplanır); EUR hep kurla. Vitrin fiyatı her yerde `Market` (gönderim ülkesinin bölgesi: para birimi + yüzde fark) ile `Product.PriceIn` üzerinden (bkz. HAFIZA 2026-12-27 kararı). Siparişte o anki tutar saklanır.
- CSP sıkı: inline script/style, `style=""`, `on*=""` yok. Yeni dış kaynak gerekirse `SecurityHeadersMiddleware`'e bilinçli eklenir.
- String karşılaştırma ve formatlamada kültür/`StringComparison` açıkça belirtilir (Türkçe "İ/ı" tuzağı).
- MediatR, AutoMapper vb. ticari lisanslı kütüphaneler kullanılmaz. Yeni paket eklemeden önce kullanıcıya danışılır.
- PowerShell 5.1 ile UTF-8 dosya okuyup yazma (Türkçe karakterleri bozar); dosya düzenlemesi Edit/Write araçlarıyla.

## Alt ajanlar (`.claude/agents/`)
developer (Sonnet), test-writer (Sonnet), helper (Haiku). Ödeme, sipariş, kimlik doğrulama, migration ve altyapı dosyalarına dokunmazlar. Bitti = `dotnet build` 0 uyarı + `dotnet test` geçiyor. Orkestratör her işi diff okuyarak kontrol eder.
