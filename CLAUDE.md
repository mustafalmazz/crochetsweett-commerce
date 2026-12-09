# CrochetSweett

El yapımı tığ işi ürünler için e-ticaret sitesi (TR/EN, TL/USD, yurt dışına satış).

## Önce oku
- **docs/HAFIZA.md**: gereksinimler, kararlar, açık konular, ilerleme. Oturum başında oku. Önemli bir karar ya da ilerleme olduğunda güncelle; ilerleme günlüğüne tarihli bir satır ekle.
- Bir karar HAFIZA.md'de yazılıysa yeniden tartışma. Değişmesi gerekiyorsa kullanıcıya danış.

## Teknoloji
.NET 10 · ASP.NET Core MVC · htmx · Alpine.js · kendi CSS tasarım sistemi · EF Core + SQL Server · Cloudinary · iyzico (Checkout Form) · Windows paylaşımlı hosting

## Değişmez kurallar
- Gizli bilgiler (API anahtarları, connection string'ler) repoya girmez; geliştirmede `dotnet user-secrets` kullanılır.
- Kart bilgisi uygulamaya hiç gelmez; ödeme iyzico'nun formunda alınır. Ödeme sonucu sunucu tarafında iyzico'dan tekrar doğrulanır.
- Sürekli çalışan arka plan servisi yazma (hosting uygulamayı uyutabilir). Zamanlanmış işler bir endpoint + hosting cron'u ile yapılır.
- Görseller sadece `IImageService` üzerinden; veritabanında tam URL değil, Cloudinary public_id saklanır.
- Kullanıcıya görünen her metin TR ve EN kaynak dosyalarından gelir; view'lara sabit metin yazılmaz.
- Fiyatlar para birimi başına ayrı saklanır (decimal); kur dönüşümü yapılmaz.

## Alt ajanlar
- Ödeme, sipariş, kimlik doğrulama/yetkilendirme ve EF migration dosyalarını değiştirme.
- Sana verilen görevin dosya listesi dışına çıkma; mevcut örnek modülün kalıbını takip et.
- Bitti = `dotnet build` hatasız + `dotnet test` geçiyor.
