# CrochetSweett — Proje Hafızası

Bu dosya projenin kalıcı hafızasıdır. Kararlar, gereksinimler, açık konular ve ilerleme burada tutulur.
Her oturumun başında okunur, önemli bir karar ya da ilerleme olduğunda güncellenir.
Kural: bir karar değişirse eskisini silme, üstünü çiz ve tarihli yeni kararı yaz.

Son güncelleme: 2026-12-10

---

## 1. Proje özeti

- **Müşteri:** El yapımı tığ işi ürünler satan bir satıcı. Instagram: @crochetsweett. Şu an ağırlıkla Etsy'de, ayrıca eBay ve Instagram DM üzerinden satıyor.
- **İlişki:** Satıcı geliştiricinin arkadaşı, iş ücretsiz yapılıyor.
- **Amaç:** Etsy'den bağımsız, komisyonsuz, kendi markasıyla satış yapan bir e-ticaret sitesi. Etsy'den ayrılma sebebi yüksek komisyon.
- **Örnek alınan site:** hobium.com (Shopify üzerinde kurulu bir hobi malzemesi mağazası). Sadece ilham kaynağı; iş modeli farklı.
- **Çalışma şekli:** Claude orkestratör. Mimari ve kritik kodu Claude yazar; rutin işleri daha ucuz modellerle çalışan alt ajanlara devreder ve onların işini kontrol eder. Geri dönüşü zor kararlarda kullanıcıya danışılır.
- **Öncelik:** Kaliteden ödün vermeden düşük maliyet. Tasarıma özel önem verilecek; tasarım Claude'un yaratıcılığına bırakıldı.

## 2. İş gereksinimleri

| Konu | Durum |
|---|---|
| Satıcının konumu | Türkiye, şirketi var |
| Sipariş hacmi | Şu an nadir |
| Müşteriler | Dünyanın her yerinden, ağırlıkla yurt dışı; Türkiye'ye de satılacak |
| Dil | İngilizce + Türkçe |
| Para birimi | TL + USD (EUR açık konu) |
| İş modeli | Müşteri bir modeli (taslak) seçip peşin öder, ürün üretilip gönderilir. Faz 1'de modeller hazır ürün gibi satılır. |
| Stok | Bir modelden birden çok satılabilir, karmaşık stok takibi gerekmiyor |
| Ürün seçenekleri | Var (renk, beden vb.), ayrıntısı açık konu |
| Katalog büyüklüğü | Instagram'daki kadar (birkaç düzine ürün) |
| Fotoğraflar | Satıcı çekiyor |
| İade | Kabul ediliyor, koşulları açık konu |
| Siteyi yönetecek kişi | Satıcı, teknik bilgisi yok → admin paneli çok sade olmalı |
| Bakım | Geliştirici (kullanıcı) |
| Alan adı | Yok, alınacak. Marka adı "CrochetSweett" olarak kalacak |
| Bütçe | Birlikte hesaplanacak; aylık sabit gider minimum tutulacak |
| Teslim tarihi | Yok |

## 3. Kararlar

| Tarih | Karar | Gerekçe |
|---|---|---|
| 2026-12-09 | Sıfırdan yazılacak, Shopify kullanılmayacak | Satış az olduğu için SaaS ücretleri gelire oranla pahalı; kodu Claude yazıyor; özel tasarım isteniyor |
| 2026-12-09 | Backend: **.NET 10 (LTS)** | .NET 8 ve 9'un desteği Kasım 2026'da bitti. .NET 10'un desteği Kasım 2028'e kadar sürüyor |
| 2026-12-09 | Ön yüz: **ASP.NET Core MVC + htmx + Alpine.js**, kendi CSS tasarım sistemi | Tek dil ve tek uygulama, bakımı kolay, SEO dostu. Kullanıcı MVC'yi biliyor |
| 2026-12-09 | Admin paneli aynı uygulamada, aynı teknolojiyle | Tek deploy |
| 2026-12-09 | Veritabanı: **SQL Server** (EF Core) | Kullanıcının tercihi. Görseller DB'de tutulmadığı için Express sürümünün 10 GB sınırı sorun değil |
| 2026-12-09 | Görseller: **Cloudinary** | Otomatik küçültme ve format dönüşümü; ücretsiz kota bu ölçeğe yeter. DB'de sadece public_id saklanır, servis `IImageService` arkasında |
| 2026-12-09 | Ödeme: **iyzico**, Checkout Form (kart bilgisi bize gelmez) | Türk şirketi için uygun; Multi Currency ile USD/EUR/GBP destekliyor |
| 2026-12-09 | Barındırma: **Windows (Plesk) paylaşımlı hosting** (henüz seçilmedi) | Sunucu yönetimi yükü yok, MSSQL dahil. VPS + Docker fikri bunun yerine bırakıldı |
| 2026-12-09 | Fiyatlar her para birimi için admin panelinden elle girilir | Anlık kur dönüşümünden basit; müşteri yuvarlak fiyat görür |
| 2026-12-09 | GitHub: `mustafalmazz/crochetsweett-commerce`, varsayılan dal `main`; düzenli push yapılır. Kullanıcı ayrı dal istemiyor, doğrudan `main`'de çalışılır | Kullanıcı repoyu oluşturdu |
| 2026-12-09 | İlk sürümde müşteri üyeliği yok, **sadece misafir alışverişi**. Sipariş takibi e-postadaki link + sipariş no ile. Veri modeli ileride üyelik eklenebilecek şekilde | Sipariş az, müşteri çoğunlukla tek seferlik; üyelik ek iş ve KVKK riski getirir |
| 2026-12-09 | **Varsayılan dil İngilizce**, URL'de dil öneki (`/en`, `/tr`). Tarayıcısı Türkçe olan ziyaretçi `/tr`'ye yönlendirilir. Para birimi dilden bağımsız: TR ziyaretçiye TL, diğerlerine USD varsayılan; müşteri değiştirebilir | Müşterilerin çoğu yurt dışından |
| 2026-12-09 | Mimari: Clean Architecture, 4 proje (Domain, Application, Infrastructure, Web) + UnitTests + IntegrationTests. Katman bağımlılıkları testle denetlenir | Sınırlar net olunca alt ajan hataları azalır |
| 2026-12-09 | MediatR ve AutoMapper **kullanılmaz** (2025'te ticari lisansa geçtiler); düz servis sınıfları ve elle mapping | Lisans riski yok, kod daha okunur |
| 2026-12-09 | Admin girişi: ASP.NET Core Identity, tek admin, 2FA destekli | |
| 2026-12-10 | 2FA kurulumunda QR için QRCoder (MIT) paketi | Kullanıcı onayladı |
| 2026-12-09 | Geliştirmede veritabanı: LocalDB | Makinede kurulu, Docker yok |
| 2026-12-09 | **Veri modeli onaylandı** (docs/VERI-MODELI.md): seçenek + fiyat farkı modeli (kombinasyon varyantı yok); çeviriler `_En/_Tr` kolonlarında; yayın için 3 para biriminde fiyat + 2 dilde ad/slug zorunlu; ürün başına tek kategori; sepet DB'de; kargo bölge bazlı (geçici) | Siparişe göre üretim, stok yok; basitlik |
| 2026-12-09 | **Tasarım konsepti "Yarn & Ink" onaylandı** (artifact linki 6b'de) | |

### Mimari kısıtlar (hosting yüzünden)

- Sürekli çalışan arka plan servislerine güvenilmez (uygulama havuzu uykuya geçebilir).
- Ödeme sonucu iyzico callback'i ile işlenir; zamanlanmış işler hostingin cron'u ile bir endpoint çağırarak tetiklenir.
- Yayın gerekirse self-contained publish ile yapılır.
- Kod taşınabilir kalmalı (ileride VPS'e veya buluta geçiş kolay olsun).

### iyzico notları

- Döviz ile ödeme için **Multi Currency eklentisi** satıcının iyzico panelinden açtırılmalı.
- Döviz ile ödemede sadece Visa ve Mastercard kabul ediliyor; Amex reddedilebilir.
- Taksit sadece TL ödemelerde var.
- Komisyon oranları satıcı başvururken iyzico'dan teyit edilecek.
- **Entegrasyon (2026-12-10):** Resmi SDK yerine kendi küçük istemcimiz (`IyzicoGateway`, paket eklenmedi): Checkout Form initialize + detail, IYZWSv2 imzası, sonuç yanıtı imzası doğrulanır. Tek çekim (`enabledInstallments: [1]`), sepet kalemleri + ayrı "Kargo" kalemi = toplam. TC kimlik no müşteriden istenmiyor, yer tutucu `11111111111` gönderiliyor. Ayarlar: `Iyzico:ApiKey`, `Iyzico:SecretKey` (user-secrets / ortam değişkeni), `Iyzico:BaseUrl` (varsayılan sandbox; canlıda `https://api.iyzipay.com`).
- **Akış:** Ödeme formu → sipariş (PendingPayment) + ödeme denemesi (Payment, benzersiz conversationId) → iyzico sayfası. Dönüş: iyzico tarayıcıyı `/{dil}/orders/{no}/payment-result?key=...` adresine `token` ile POST eder (antiforgery yok, başka siteden). Token'a güvenilmez, sonuç iyzico'ya sorulur; deneme bu siparişe ait, tutar/para birimi eşit ve fraudStatus=1 ise sipariş "Ödendi", sepet boşaltılır (`Order.CartId`). Başarısızsa sipariş sayfasında "Şimdi öde" ile yeni deneme. iyzico ayarlı değilse sipariş yine kaydedilir, müşteriye "ödeme şu an kullanılamıyor" denir.
- **Sandbox'ta doğrulanacaklar** (doküman net değildi): ödeme sayfası alan adı (CSP `form-action` `https://*.iyzipay.com` varsayıyor), `paymentStatus` değerleri, yanıt imzası biçimi (tutmazsa ödeme "doğrulanamadı" kalır, log'da "imzası doğrulanamadı"), yer tutucu TC no ve yurt dışı adres kabulü.
- **Sonradan sorgulama:** Ödeme denemesinde iyzico token'ı saklanır (`Payment.ProviderToken`). Bakım işi 20 dakikadan eski bekleyen denemeleri iyzico'ya sorar (müşteri dönmediyse, inceleme bittiyse, iyzico o an cevap vermediyse). Aynı doğrulama kodu (deneme/sipariş/tutar eşleşmesi) kullanılır. İkinci başarılı deneme "çift ödeme" olarak Critical loglanır.

## 4. Ajan stratejisi

| Rol | Model | İş |
|---|---|---|
| Orkestratör | Opus (ana oturum) | Mimari, veri modeli, ödeme ve sipariş, güvenlik, tasarım sistemi, ilk örnek modül, tüm kontroller |
| Geliştirici | Sonnet | Örnek modülü takip ederek CRUD ekranları ve sayfalar |
| Test | Sonnet | Birim ve entegrasyon testleri |
| Yardımcı | Haiku | Çeviri dosyaları, örnek veri, doküman okuma |

Kurallar: Küçük ya da kritik işler devredilmez. Devredilen her iş build, test ve diff okuması ile kontrol edilir. Paralel çalışan ajanlar farklı dosyalarda çalışır. Ajanlar ödeme kodunu ve migration'ları değiştiremez.

## 5. Faz planı

- **Faz 0:** Git, proje iskeleti, CLAUDE.md, ajan tanımları, tasarım konsepti ← TAMAMLANDI (2026-12-09)
- **Faz 1:** Katalog (kategori, ürün, seçenekler, çoklu dil/para birimi), admin paneli, admin 2FA, SEO, taslak önizleme ← KOD TAMAMLANDI (2026-12-10)
- **Faz 2:** Sepet, sipariş, iyzico ile ödeme ← KOD BÜYÜK ÖLÇÜDE TAMAM (sandbox denemesi kullanıcının anahtarlarını bekliyor; e-postalar hazır, SMTP hesabı bekleniyor)
- **Faz 3:** Yasal sayfalar, hosting'e yayın ← KOD TARAFI HAZIR (yasal sayfalar + admin düzenleme, bakım cron'u, panelde yayına hazırlık listesi, docs/YAYIN.md). Bekleyenler: hosting, alan adı, yasal metinler, canlı iyzico, Cloudinary

Sonraki fazlar (fikir): özel sipariş talep ve teklif akışı (satıcının asıl farkı olabilir), stoğa girince haber ver, yorumlar, kargo entegrasyonu, e-fatura otomasyonu.

## 6. Açık konular

**Satıcıya sorulacaklar**
- [ ] Fiyat aralığı
- [ ] Ürün seçenekleri tam olarak neler, fiyatı değiştiriyor mu
- [ ] Ürün başına üretim süresi
- [ ] Para birimleri: EUR da olacak mı
- [ ] Kargo firması ve ücret hesabı (Türkiye / yurt dışı)
- [ ] İade koşulları (süre, kargo ücretini kim öder)
- [ ] Etsy kazancının hangi hesaba çekildiği

**Satıcının başlatacağı işler**
- [ ] iyzico üye işyeri başvurusu + Multi Currency eklentisi
- [ ] Yasal metinler (mesafeli satış sözleşmesi, ön bilgilendirme formu, KVKK, çerez politikası); mali müşavir veya avukatla
- [ ] e-Arşiv fatura ve e-ihracat süreci; başta elle, mali müşavir sistemiyle

**Kullanıcının yapacakları**
- [x] .NET 10 SDK kurulumu (10.0.405, 2026-12-09)
- [ ] Hosting firması seçimi (kriterler aşağıda)
- [ ] Alan adı
- [ ] Cloudinary hesabı, iyzico sandbox hesabı (anahtarlar user-secrets'a; asla repoya değil)
- [ ] Satıcıdan gerçek ürün fotoğrafları ve açıklamaları
- [ ] Avukata sorulacak: KVKK aydınlatma metni iletişim formu, özel sipariş talebi (ad, e-posta, telefon, fotoğraf) ve ürün yorumu (görünen ad, ülke, fotoğraf) verilerini de kapsamalı; saklama süreleri.
- [ ] E-posta gönderim hesabı (SMTP): hosting'in e-posta hesabı ya da Brevo/Mailgun gibi bir servis; gönderen adres alan adından, DNS'e SPF + DKIM. Bilgiler hosting'de `Email__*` ortam değişkeni (YAYIN.md). Admin > E-postalar'dan deneme gönderilir.
- [ ] iyzico'nun resmi "iyzico ile öde" logo bandı (üye işyeri panelinden) alt bilgiye konmalı; şu an metin rozetleri var.
- [ ] Satıcı admin > Site içeriği: Hakkımızda metni ve fotoğrafı, WhatsApp numarası, e-posta, Instagram; admin > SSS: soruları girmeli (boşken sayfalar ve menü bağlantıları gizli).
- [ ] Avukata sorulacak: mesafeli satış sözleşmesi ve ön bilgilendirme formu her sipariş için alıcı/ürün/fiyat bilgisiyle doldurulmuş olarak mı sunulmalı (şu an sabit metin)? Gerekirse sipariş bazlı sözleşme (sipariş sayfasında + e-postada) eklenecek.

**Hosting seçim kriterleri:** ASP.NET Core Hosting Bundle kurulu; MSSQL dahil (≥1 GB); uygulama havuzunun uyku süresi ayarlanabilir; ücretsiz SSL; günlük yedekleme; Web Deploy/FTP; cron; sunucu TR/AB'de (KVKK).

## 6b. Teknik notlar ve Faz 1'e devredilenler

- **Tasarım konsepti ("Yarn & Ink"):** https://claude.ai/artifact/KUSsUpYBXdCfWQDobPFsGR — renkler Ink #1F2A44, Berry #B8336A (birincil aksiyon), Sunflower #F2B33D, Sage #4E6E58, Paper #FBF7F2, Linen #F1E9DE; yazı tipleri Bricolage Grotesque (başlık) + Figtree (gövde). Onaylandı.
- **Fontlar ve JS kütüphaneleri sitede self-host edilecek** (CSP `font-src/script-src 'self'`, ayrıca KVKK: Google Fonts'a ziyaretçi IP'si gitmesin). htmx ve Alpine **CSP build** sürümleri `wwwroot/lib`'e sabit sürümle konacak (Faz 1 başı).
- **Admin 2FA:** Hazır (authenticator + 10 tek kullanımlık kurtarma kodu, "bu tarayıcıyı 30 gün hatırla", kapatma kodla onaylı). Kurulumda QR kodu (QRCoder 1.9.0, kullanıcı onayladı; matristen kendi SVG'miz üretilir, çünkü kütüphanenin hazır çıktıları style/data: gerektirir), yedek olarak elle anahtar + otpauth bağlantısı. Kurulum ve kurtarma kodu sayfaları `no-store`. Canlıya çıkmadan önce satıcının hesabında açılmalı.
- **Ondalık girişi:** Admin tr-TR çalışır; `FlexibleDecimalModelBinder` "12,50" ve "12.50"yi aynı okur, belirsiz girişi reddeder. Fiyat alanları `type="text" inputmode="decimal"`.
- **Ürün seçenek formu (vitrin):** Radyo adları grup başına `g{grupId}` (tek ad olursa tarayıcı farklı grupları tek grup sayar). Fiyat uç noktası `/{dil}/p/{slug}/price` hem `g{id}=` hem `v=` kabul eder. Faz 2'deki sepete ekle formu aynı adlandırmayı kullanmalı.
- **Admin ürün düzenleme:** Tek sayfada birden çok form, alanlar `asp-for` yerine elle (`name`/`value`), çünkü `asp-for` aynı addaki alanlara ModelState değeri sızdırır. Başarısız POST'ta sayfa yeniden çizilirken `GetAsync` DbContext takibini temizler; kaydedilmemiş değişiklik ekrana sızmaz. Çakışmada kullanıcı girdisi değil güncel veri gösterilir.
- **SEO:** `/robots.txt`, `/sitemap.xml` (iki dil + hreflang), canonical, Open Graph/Twitter, ürün sayfasında schema.org Product JSON-LD (`availability: MadeToOrder`). JSON-LD `<script type="application/ld+json">` çalıştırılmayan bir veri bloğu; inline script yasağına tek bilinçli istisna. **Canlıda `Site:PublicBaseUrl` ayarlanmalı** (ör. https://alanadi.com); yoksa mutlak adresler isteğin Host başlığından üretilir.
- **Admin önizleme:** `/admin/products/preview/{id}?lang=en` taslağı vitrin görünümüyle çizer (noindex, no-store, fiyat htmx'i kapalı). Admin istekleri tr kültüründe; önizleme dili `PreviewCultureAttribute` (result filter) ile ayarlanır. Kültür AsyncLocal olduğu için action içinde değiştirmek view'a taşınmaz. Vitrin view'ı admin'den de çizildiğinden partial'lar tam yolla çağrılır.
- **`asp-validation-summary="All"`** hata yokken `style="display:none"` basar (CSP ihlali). Ya `ModelOnly` kullan ya da `@if (!ViewData.ModelState.IsValid)` içine al. `Admin_pages_have_no_inline_styles` testi denetler.
- **Admin görsel kontrolü için önizleme ortamı:** LocalDB'de `CrochetSweett_Preview` veritabanı + test admini (`admin@test.local`, şifre oturumda üretilir, repoya girmez). Uygulama ortam değişkenleriyle bu DB'ye yönlendirilir; kullanıcının gerçek admin şifresi kullanılmaz. Sıfırlamak için DB silinir, ilk açılışta admin yeniden oluşur.
- **Alt ajan çalışma ağaçları:** `.claude/worktrees/` (gitignore'da). Ajanlar commit atmaz; orkestratör diff'i okuyup dosyaları ana ağaca kopyalar.
- **Sepet:** DB'de (`Carts`/`CartItems`), cookie `cs_cart` sadece Guid taşır (HttpOnly, Secure, Lax, 30 gün, zorunlu cookie). Fiyat saklanmaz; her gösterimde `Product.CalculateUnitPrice` ile o anki dil/para biriminde hesaplanır. Aynı ürün + aynı seçim tek satır (`OptionValueIds` sıralı "12,40"). Satır başına en fazla 10 adet, sepette en fazla 30 satır. Yayından kalkan / seçeneği bozulan ürün satırda "artık mevcut değil" olarak kalır, toplama girmez. Ekle/güncelle iki yoldan çalışır: htmx (parça + başlık rozeti `hx-swap-oob`) ve JS'siz PRG. Servis hata metni değil `CartProblem` kodu döndürür (vitrin iki dilli). `ICartService.PurgeAbandonedAsync` hazır; onu çağıran cron uç noktası henüz yok (Faz 3, hosting cron'u ile).
- **Kargo:** 4 bölge (Türkiye, Avrupa, ABD ve Kanada, dünyanın geri kalanı) `Checkout` migration'ında eklendi. **Ücretler yer tutucu** (₺150/$5/€5, ₺1200/$30/€28, ₺1400/$35/€32, ₺1600/$40/€37); satıcı admin > Kargo'dan güncellemeli. Bölge ülke listeleri şimdilik sadece migration ile değişir.
- **Ödeme sayfası ve sipariş:** `/{dil}/checkout`. Tutarlar formdan alınmaz, sunucuda yeniden hesaplanır. Sipariş `PendingPayment` açılır, sepet ödeme onaylanana kadar boşaltılmaz. Sipariş numarası `CS-yyMM-XXXXX` (rastgele 5 karakter, karışan harfler yok; sıralı değil, sipariş hacmini ele vermez; benzersiz index + çakışmada yeniden üretim). Misafir sipariş sayfası `/{dil}/orders/{numara}?key=...`: anahtarın sadece SHA-256 özeti DB'de, karşılaştırma sabit zamanlı, yanlış anahtar 404, sayfa no-store + noindex. Yasal onay kutusu zorunlu, onay anı `TermsAcceptedAt` olarak saklanır; **onay metnindeki sözleşmelere Faz 3'te bağlantı verilecek**. Ülke listesi `Countries` (240 ülke, TR/EN ad; helper ajanı üretti, gözden geçirildi). Vitrin form hataları resx anahtarı (`Validation.*`); DataAnnotations yerelleştirmesi SharedResource'a bakar.
- **Yasal sayfalar:** 5 metin (ön bilgilendirme, mesafeli satış, iade, KVKK, çerez) `LegalDocuments` tablosunda, admin > Yasal metinler'den TR+EN düz metin olarak girilir (HTML yok; `# ` başlık, `## ` alt başlık, `- ` madde, boş satır paragraf; `LegalText` her şeyi kodlar). Vitrin `/{dil}/legal/{slug}` (dil başına slug, `LegalPages`), boşsa "hazırlanıyor" + noindex. Alt bilgide "Bilgi" sütunu; ödeme sayfası onay metni ve KVKK notu bu sayfalara yeni sekmede bağlanır. Arayüzü developer ajanı (worktree'de) yaptı, diff okunup birleştirildi; biçimlendirici başlık/maddeyi boş satırsız da tanıyacak şekilde düzeltildi.
- **E-posta (2026-12-11):** Giden kutusu (`OutboxEmails`): e-posta iş kaydıyla aynı `SaveChanges`'te kuyruğa girer (kimlik gerekiyorsa hemen ardından); içerik saklanmaz, gönderim anında kayıttan üretilir. Gönderim: POST istekleri bittikten sonra (`EmailFlushMiddleware`, `Response.OnCompleted`, kendi DI kapsamı) ve bakım cron'unda; aynı e-postayı iki istek göndermesin diye `TryClaimAsync` (5 dk kira). Hata → 1, 4, 9… dk sonra tekrar, 8 denemede bırakılır (admin > E-postalar'dan "Tekrar dene"). .NET `SmtpClient`, ek paket yok; geliştirmede `Email:PickupDirectory` (`App_Data/mail-dev`, .eml). Müşteri e-postaları siparişin/talebin dilinde resx `Email.*`, Reply-To satıcı; satıcı bildirimleri Türkçe, Reply-To müşteri. HTML tablo düzeni + satır içi stil (e-posta istemcileri için; site CSP'si kapsamı dışında) + düz metin sürümü. E-postadaki sipariş bağlantısı için erişim anahtarı Data Protection ile şifreli saklanır (`Order.ProtectedAccessToken`; özet ayrıca duruyor). Satıcı adresi: `Email:SellerAddress` yoksa Site içeriğindeki iletişim e-postası. Gönderilenler: OrderConfirmed (ödeme onayında), OrderInProduction, OrderShipped, CustomQuoteReady; satıcıya SellerNewOrder/Message/CustomRequest/Review. Formlardan müşteriye otomatik "aldık" e-postası **yok** (doğrulanmamış adrese gönderim kötüye kullanılabilir).
- **Özel sipariş teklifi (2026-12-11):** Admin talep sayfasında fiyat (TRY/USD/EUR) + hazırlama günü + müşteriye açıklama; ilk kayıtta gizli bağlantı anahtarı üretilir (özet + şifreli kopya), güncellemede aynı bağlantı geçerli kalır. Bağlantı e-postayla ve/veya WhatsApp'tan (hazır metin) gönderilir: `/tr/ozel-siparis/teklif/{no}?key=` · `/en/custom-order/quote/{no}?key=`. Müşteri ödeme sayfasının aynı alanlarıyla (`_OrderFields`) adres girer; tekliften tek satırlı (`OrderLine.Custom`, ProductId yok → yorum yazılamaz) "ödeme bekleniyor" sipariş açılır ve normal iyzico akışı işler. Fiyat formdan değil tekliften, kargo bölge ücretinden. Tekrar gönderimde önceki ödenmemiş sipariş iptal edilir (ödeme denemesi sürüyorsa aynı sipariş kullanılır). Ödeme onayında teklif "ödendi", talep "Anlaşıldı" olur; ödenmiş teklif değiştirilemez.
- **Arayüz paketi 1 (2026-12-12):** Tam ekran galeri yerel `<dialog>` + site.js (kütüphane yok); yakınlaştırma için `ImageSize.Zoom` (2400 px). Mini sepet ve arama paneli de `<dialog>` (mobil menünün `.drawer` sınıfıyla çakışmasın diye mini sepet `.side-sheet`). Mini sepet: htmx `HX-Trigger: cart-added` + out-of-band `#mini-cart-body`; JS'siz yol değişmedi. Arama: ürün sayısı küçük olduğu için adlar belleğe alınıp `SearchText.Fold` ile Türkçe harf/aksan duyarsız eşleştirilir (SQL collation'ına bağlı değil); ad (iki dil) + kategori adı, açıklama aranmaz. Sonuç sayfası `/{dil}/search` noindex. Satış özeti Türkiye saati sabit UTC+3, ciro para birimi başına ayrı (kur dönüşümü yok), ödenmiş sayılanlar Paid/InProduction/Shipped/Delivered. Alt bilgideki ödeme işaretleri metin rozetleri; yayında iyzico'nun resmi logo bandı (iyzico panelinden) konmalı. Grafikler SVG nitelikleriyle (CSP: `style=""` yok).
- **Mesaj ve sadelik (2026-12-12, kullanıcı kararı):** Sitede "her ürün siparişe özel örülür" denmez (rozetler, hero, metinler, e-posta kaldırıldı/değiştirildi); "el yapımı" vurgusu ve "N günde kargoda" süresi kalır. Özel sipariş (teklif) akışındaki "sizin için örülür" metinleri doğru olduğu için kalır. JSON-LD availability `InStock`. Site daha minimal: ana sayfada tek görselli hero + tek ana düğme, "nasıl işler" bölümü yok, kategori kutuları ve güven ikonları tek renk, yardım bandı düz zemin, ürün kartında rozet yok. Kullanıcı için en önemlileri: kullanıcı dostu ve tam responsive.
- **Ürün listesi (2026-12-12):** `?sort=` (new, price-asc, price-desc; varsayılan öne çıkanlar, adreste görünmez), sıralama bellekte (`Web/Catalog/ProductListing`), "en yeni" = büyük ürün kimliği. Kategori çipleri 2+ görünür kategoride. Renk/fiyat filtresi ürün sayısı artınca (renkler ürüne özel tanımlı, ortak palet yok).
- **Ana sayfa vitrini (2026-12-12):** Otomatik dönen slider yok. Adminden en fazla 3 görsel (`HomeSlide`: fotoğraf, TR/EN başlık, isteğe bağlı metin ve düğme yazısı, hedef: tüm ürünler / kategori / ürün / özel sipariş). Ziyaretçi kaydırarak, oklarla ya da noktalarla gezer. Hedef sonradan gizlenirse düğme "Tüm ürünler"e gider. Etkin görsel yoksa varsayılan karşılama görünür.
- **Favoriler (2026-12-12):** Üyelik yok; ürün kimlikleri `cs_fav` çerezinde (en fazla 60, 1 yıl, kişisel veri yok). Kalp durumu ve sayaç tarayıcıda çerezden boyanır, sayfalar kişiye özel çizilmez. Favoriler sayfası (`/tr/favoriler`, `/en/favorites`) noindex.
- **Paket fişi (2026-12-12):** Admin sipariş detayından yazdırılan fiş (fiyat yok, hediye paketine uygun); müşteriye giden metinler siparişin dilinde. Ödenmemiş ve iptal siparişte buton görünmez.
- **Başlık kırılma noktası:** 1080 px altında menü düğmesi (4 kategoriyle başlığın doğal genişliği ~1070 px). Kategori artarsa ana menü taşmaz, yatay kayar.
- **Yayın paketi:** `wwwroot/uploads-dev` (geliştirme görselleri) ve `appsettings.Development.json` yayına girmez (csproj). Statik dosyalar yayında Brotli/gzip ile sıkıştırılmış ve parmak izli (MapStaticAssets; site.css 89 KB → 14 KB). Dinamik HTML sıkıştırılmaz (HTTPS'te BREACH riski; sayfalar zaten 15–40 KB).
- **Hata sayfalarında dil:** rota eşleşmese de dil adresin ilk bölümünden okunur (`/tr/...` → Türkçe 404). 404'te arama kutusu ve "Tüm ürünler" var.
- **Bakım cron'u:** `/jobs/maintenance` (GET/POST), `Jobs:Key` (≥32 karakter) `X-Job-Key` başlığı ya da `?key=` ile; yanlış/yoksa 404. Sırayla: bekleyen ödemeleri sor → 3 günü geçmiş ve bekleyen denemesi olmayan ödenmemiş siparişleri iptal et → 30 gündür dokunulmayan sepetleri sil. Saatte bir çağrılması önerilir (YAYIN.md).
- **Yayına hazırlık listesi:** Admin panel ana sayfası: iyzico (ayarlı + canlı), Cloudinary, yasal metinler, kargo ücretleri (hiç kaydedilmemiş bölge = yer tutucu), yayında ürün, admin 2FA, `Site:PublicBaseUrl`, `Jobs:Key`. `ISiteReadiness` + `ReadinessChecklist`.
- **Data Protection:** Canlıda anahtarlar `App_Data/keys`'te (paylaşımlı hostingde profil yok; yoksa her yeniden başlatmada oturumlar düşer). `appsettings.Production.json`: iyzico canlı adres, dosya log'u.
- **CSP `form-action`:** iyzico ödeme sayfasına yönlendirme için bilinçli olarak `https://*.iyzipay.com` eklendi; sunucu da yönlendirme adresinin https ve iyzipay.com alan adında olduğunu denetler.
- **PowerShell 5.1 UTF-8 tuzağı:** `Get-Content`/`Set-Content` Türkçe karakterleri bozuyor; dosya düzenlemeleri Edit/Write ile.
- **Paket sürümleri:** Microsoft.* paketlerinde 10.0.x'te kal (NuGet'te 11.x var ama net11 içindir).
- Geliştirme makinesinde: .NET SDK 10.0.405, runtime 10.0.16, LocalDB, SQL Express; Docker ve `gh` CLI yok.
- **LocalizedText = EF complex type** (`{Ad}_En`/`{Ad}_Tr` kolonları). EF Core 10 complex type kolonuna index tanımlatmıyor: slug benzersiz index'leri (`UX_Categories_Slug_*`, `UX_Products_Slug_*` — ürünlerde boş slug hariç filtreli) `Catalog` migration'ında **elle** eklendi, snapshot'ta yok. Bu tabloları yeniden oluşturan bir migration yazılırsa elle tekrar eklenmeli; `CatalogPersistenceTests` bozulursa yakalar.
- **Aggregate eşzamanlılığı:** `AuditInterceptor` alt kayıt (fiyat, görsel, seçenek) değişince kök kaydın `UpdatedAt`'ini de günceller → kök satır yazılır, `RowVersion` değişir, çakışma yakalanır. Servisler `DbUpdateConcurrencyException`'ı `OperationResult.Conflict()`'e çevirmeli.
- **Domain kuralı:** Yayındaki ürünü eksik bırakacak değişiklik, nesneye dokunmadan önce reddedilir (`RejectIfPublished`). Taslakta her şey serbest; eksikler `GetPublishProblems()` ile admin'e kontrol listesi olarak gösterilir.
- **Görseller:** `Images:CloudName/ApiKey/ApiSecret` (user-secrets / hosting) varsa Cloudinary; yoksa ve `Images:AllowLocalFallback=true` ise (sadece Development/Testing) `wwwroot/uploads-dev`. Dosya türü uzantıdan değil ilk baytlardan doğrulanır (JPG/PNG/WEBP/HEIC, en fazla 15 MB; SVG yok).
- **Admin örnek modülü:** `ICategoryAdminService` (Application) + `CategoryAdminService` (Infrastructure) + `OperationResult` (alan bazlı hatalar). Yeni admin modülleri bu kalıbı izler.

## 7. İlerleme günlüğü

- **2026-12-09:** Gereksinimler toplandı, teknoloji kararları verildi, proje klasörü oluşturuldu, .NET 10 SDK kuruldu, bu hafıza dosyası oluşturuldu. Git deposu kuruldu ve GitHub'a (crochetsweett-commerce) bağlandı.
- **2026-12-09 (Faz 0):** Solution iskeleti (4 katman + 2 test projesi), sıkı derleme kuralları, merkezi paketler, Money tipi, TR/EN rotalar, para birimi seçimi, güvenlik başlıkları, admin girişi (Identity, kilitleme, hız sınırı), sağlık kontrolü, Serilog, ilk migration, 42 test (birim + gerçek SQL Server ile entegrasyon + mimari), GitHub Actions CI, alt ajan tanımları. Veri modeli taslağı ve tasarım konsepti onaya sunuldu ve onaylandı. GitHub CI ilk çalışmada geçti. Not: repo herkese açık (public); kullanıcıya gizli yapma önerildi.
- **2026-12-09 (Faz 1, ara):** htmx 2.0.11, Alpine CSP 3.17.6 ve fontlar self-host edildi. CloudinaryDotNet 1.29.3 eklendi. Katalog domain'i (Category, Product + fiyat/görsel/seçenek, yayınlama kuralları, birim fiyat hesabı), EF eşlemeleri + `Catalog` migration'ı, denetim interceptor'ı, görsel servisi (Cloudinary + yerel), kategori servisleri. 82 test geçiyor. Sırada: CSS tasarım sistemi, kategori admin ekranları (örnek modül), sonra alt ajanlara ürün admin + vitrin.
- **2026-12-09 (Faz 1, ara 2):** "Yarn & Ink" tasarım sistemi `site.css`'e (token'lar, katmanlar, bileşenler) ve `admin.css`'e aktarıldı. Vitrin düzeni (duyuru şeridi, kategori menüsü, mobil menü ve dil/para birimi paneli `<details>` ile JS'siz, alt bilgi), yeni ana sayfa, kategori sayfası (`/{dil}/c/{slug}`, dil değiştirici karşı slug'a gider). Kategori admin CRUD (örnek modül: `AdminControllerBase.Apply/Flash`, PRG). Örtük required kapatıldı + model binding mesajları TR/EN. 87 test geçiyor. **Görsel kontrol bekliyor:** geliştirme HTTPS sertifikası bu makinede güvenilir değil (`dotnet dev-certs https --trust` kullanıcı onayıyla).
- **2026-12-09/10 (Faz 1, ara 3):** Kullanıcı dev sertifikasına güvendi; vitrin masaüstü ve mobilde görsel olarak kontrol edildi (3 küçük CSS düzeltmesi). Admin 2FA eklendi. Ürün sözleşmeleri yazılıp iki developer ajanına paralel devredildi: ürün admin ekranları ve vitrin (ürün kartı, ürün sayfası, htmx fiyat, öne çıkanlar). Diff'ler okundu; admin'de başarısız kayıttan sonra kaydedilmemiş verinin ekrana sızması düzeltildi (regresyon testiyle). Ürün sayfası örnek verilerle tarayıcıda kontrol edildi (fiyat güncellemesi, mobil, CSP). 126 test geçiyor. Sırada: Faz 1'in kalanı (bkz. faz planı), satıcı içerikleri, Cloudinary hesabı.
- **2026-12-10 (Faz 1, kapanış):** 2FA kurulumuna QR (QRCoder). SEO (robots, sitemap, canonical, OG, JSON-LD) ve "Tüm ürünler" sayfası (`/{dil}/shop`) bir developer ajanıyla yapıldı, diff okunup alındı. Admin taslak önizlemesi. Admin ekranları ilk kez tarayıcıda (önizleme DB'si + test admini) kontrol edildi: CSP ihlali (validation summary), renk için tarayıcı renk seçicisi (sadece renk kutucuğu gruplarında), sık seçenek ızgarası, yayılan düğmeler, liste fiyat biçimi düzeltildi; önizlemede fiyatlı üründe 500 hatası görsel kontrolde yakalanıp düzeltildi (test eklendi). 136 test geçiyor. **Faz 1 kod tarafı tamam**; eksik olan satıcı içerikleri (gerçek ürünler, fotoğraflar) ve Cloudinary hesabı. Sırada Faz 2: sepet, sipariş, iyzico.
- **2026-12-10 (Faz 2, sepet):** Misafir sepeti: domain (`Cart`), EF + `Cart` migration'ı, `ICartService`, ürün sayfasında adet seçici + "Sepete ekle" (htmx ile sayfada kalır, JS'siz de çalışır), başlıkta adet rozetli sepet ikonu, sepet sayfası (adet değiştir, kaldır, boş durum, sipariş özeti, üretim süresi notu). Masaüstü ve mobilde, TR/EN tarayıcıda kontrol edildi. 160 test geçiyor. Ödeme düğmesi şimdilik pasif. Sırada: kargo bölgeleri, ödeme (checkout) sayfası, iyzico.
- **2026-12-10 (Faz 2, ödeme sayfası):** Kargo bölgeleri (domain, yer tutucu ücretler, admin > Kargo ekranı, ücretsiz kargo sınırı), sipariş domain'i (Order, satırlar, durum geçmişi, ödeme denemeleri, izinli durum geçişleri, idempotent ödeme onayı), ödeme sayfası (iletişim + adres + not + yasal onay, ülkeye göre canlı kargo, mobilde özet üstte), sipariş oluşturma ve misafir sipariş sayfası. Ülke listesi helper ajanına devredildi. Masaüstü/mobil, TR/EN ve admin ekranı tarayıcıda kontrol edildi. 186 test geçiyor. Sırada: iyzico (sandbox anahtarları kullanıcıdan), e-postalar, admin sipariş ekranları.
- **2026-12-10 (Faz 2, ödeme + admin siparişler):** iyzico Checkout Form entegrasyonu (kendi istemcimiz, paket yok; dokümandan doğrulandı), ödeme başlatma/dönüş/sunucu tarafı doğrulama, idempotent onay, ödeme onayında sepetin boşalması, sipariş sayfasında "Şimdi öde" ve ödeme notları, CSP form-action genişletmesi. Admin: Siparişler (Hazırlanacak/Kargoda/Ödeme bekleyen/Tamamlanan/Tümü), sipariş detayı (sonraki adım düğmeleri, kargo firması + takip no, geçmiş, ödeme denemeleri, eşzamanlılık kontrolü; "Ödendi" elle verilemez), panelde sipariş sayıları. Testler sahte iyzico ile; 219 test geçiyor. Tarayıcıda admin ekranları ve "ödeme kullanılamıyor" akışı kontrol edildi. Sırada: kullanıcının sandbox anahtarlarıyla gerçek deneme.
- **2026-12-10 (Faz 2/3, beklemeden yapılabilenler):** Bakım cron'u (ödemeleri sonradan sorgulama için iyzico token'ı saklanıyor, ödenmemiş siparişlerin 3 günde iptali, 30 günlük sepet temizliği), yasal sayfalar (admin'den TR/EN düzenleme, vitrin sayfaları, alt bilgi ve ödeme onayı bağlantıları; arayüz developer ajanına devredildi, worktree'den birleştirildi), panelde "Yayına hazırlık" listesi, canlı için Data Protection anahtar saklama ve iyzico canlı adresi, docs/YAYIN.md yayın rehberi. 244 test geçiyor. Tarayıcıda panel, yasal metin düzenleme, vitrin sayfası ve mobil ödeme onayı kontrol edildi.
- **2026-12-10 (arayüz cilası, tam mobil uyum):** Vitrin: yapışkan buzlu üst bar, telefonda üstten açılan tam genişlik menü çekmecesi (arkası kararır, sayfa kaymaz, JS yok), ana sayfada güven şeridi (el yapımı / dünyaya kargo / güvenli ödeme) ve hero'da öne çıkan ürün fotoğrafları (fotoğraf yoksa telefonda boş çerçeve gizlenir), telefonda iki sütunlu ürün ve kategori ızgarası, ürün sayfasında kenardan kenara kare galeri ve üstte gezinti izi, sepet ve ödeme sayfasında adım göstergesi (Sepet → Teslimat bilgileri → Ödeme), alt bilgi telefonda iki sütun. Admin: telefonda üst çubuk + yatay kaydırılan menü, tablolar kart görünümü (`.table--stack` + `data-label`), form düğmeleri tam genişlik (developer ajanı yaptı, diff okunup birleştirildi; sipariş tablolarına desen orkestratörce uygulandı). 375/768/1280 px'de yatay taşma yok, tarayıcıda kontrol edildi. `.claude/launch.json`: önizleme veritabanıyla tek tıkla çalıştırma.
- **2026-12-11 (müşteri etkileşimi ve güven):** Hakkımızda (`/tr/hakkimizda`, `/en/about`), SSS (akordeon + FAQPage JSON-LD), İletişim (form + WhatsApp/e-posta/Instagram kartları), Özel sipariş talebi (3 adım, en fazla 3 ilham fotoğrafı, ürün sayfasından "bu üründen ilhamla", talep numarası OS-yyMM-XXXXX). Formlar: antiforgery, IP başına istek sınırı (`FormRateLimits`), gizli alan bot tuzağı. Ürün yorumları: sadece kargoya verilmiş siparişin satırı için, sipariş sayfasından (numara + erişim anahtarı), satır başına bir kez, fotoğraflı, satıcı onayıyla yayın, satıcı cevabı; ürün sayfasında ortalama, dağılım, "Doğrulanmış alıcı" ve JSON-LD aggregateRating; kartlarda yıldız. Ürünlere "Ölçüler ve malzeme" alanı. "Bunları da beğenebilirsiniz" (önce aynı kategori). Sepette ve ödeme sayfasında ücretsiz kargoya kalan tutar çubuğu (sepette ülke para biriminden tahmin: TRY→TR, EUR→DE, USD→US; ülke adıyla gösterilir). Menüde "Özel sipariş", alt bilgide "Yardım" sütunu, sitemap. Admin (developer ajanı, diff okunup birleştirildi): Site içeriği, SSS, Mesajlar, Özel siparişler, Yorumlar ekranları, menü rozetleri, panelde bekleyen işler, ürün düzenlemede ölçü alanı; hazırlık listesine Hakkımızda ve iletişim. Migration: `SiteContentAndEngagement`. Tarayıcıda masaüstü ve 375 px kontrol edildi; formların antiforgery eksikliği bu kontrolde yakalanıp düzeltildi. **Kararlar:** müşteri e-postaları (yeni mesaj/talep bildirimi) e-posta altyapısıyla birlikte gelecek; özel siparişin fiyat teklifi/ödeme akışı şimdilik WhatsApp/e-postayla elle, sonra sipariş bağlantısı düşünülecek.
- **2026-12-11 (e-posta bildirimleri ve özel sipariş teklifi):** Önceki girdide "sonra" denen iki iş tamamlandı. E-posta giden kutusu + SMTP + istek sonrası/cron gönderimi, 4 müşteri ve 4 satıcı e-postası (TR/EN, marka tasarımlı HTML + düz metin), admin > E-postalar (durum, son 100 e-posta, tekrar dene, deneme e-postası), panelde "E-posta bildirimleri" maddesi, YAYIN.md'ye `Email__*` ayarları ve SPF/DKIM notu. Özel sipariş teklifi: admin teklif paneli (bağlantıyı kopyala, WhatsApp'tan gönder, müşteri gibi gör), müşteri teklif sayfası (ülkeye göre canlı kargo, mobilde özet üstte), tekliften sipariş ve ödeme. Ödeme sayfasının adres alanları ortak parçaya taşındı. Migration: `EmailOutboxAndQuotes`. Tarayıcıda: teklif kaydı → e-posta dosyası oluştu, teklif sayfası masaüstü/375 px, ülke değişimi, tekliften sipariş açılması, E-postalar ekranı ve deneme e-postası kontrol edildi. Türkçe "İ" hatası (düz metin başlıkta `ToUpperInvariant`) bu kontrolde yakalanıp düzeltildi. Testler test-writer ajanına devredildi.
- **2026-12-12 (arayüz paketi 1):** Kullanıcıyla arayüz değerlendirmesi yapıldı, ilk paket onaylandı ve yapıldı: tam ekran yakınlaştırmalı galeri, kartta ikinci fotoğraf, mini sepet (yan panel / telefonda alttan), başlıkta öneri gösteren arama + sonuç sayfası, telefonda yapışkan "Sepete ekle" ve "Ödemeye geç" çubukları, kısa duyuru, ana sayfada müşteri yorumları, ödeme işaretleri, admin panelde satış özeti (ciro, 30 gün grafiği, en çok satanlar); admin ürün listesinde arama ve ürün kopyalama (developer ajanı; görseller kopyalanmaz). Tarayıcıda masaüstü/1024/375 px kontrol edildi; 1024 px'te menünün iki satıra kayması ve telefonda başlık taşması bu kontrolde düzeltildi. Sıradaki adaylar (kullanıcıya sunuldu): ürün listesinde sıralama/filtre, favoriler, seçili renk adı, Instagram galerisi, admin ürün düzenlemede sekmeler + yapışkan Kaydet, paket fişi, bülten (İYS/ticari ileti onayı gerekir).
- **2026-12-12 (sadelik + arayüz paketi 2):** Kullanıcı isteğiyle "siparişe özel" vurgusu kaldırıldı ve site sadeleştirildi (bkz. kararlar). Paket 2: ürün listesinde sıralama + kategori çipleri, ürün sayfasında seçili renk adı ("Renk: Böğürtlen"), admin ürün düzenlemede üstte sabit bölüm sekmeleri (görünen bölüm vurgulu), bilgiler/fiyatlar için yapışkan Kaydet çubuğu ve "kaydedilmemiş değişiklik" uyarısı (sayfadan çıkarken tarayıcı uyarır). Tarayıcıda 1280/768/375 px kontrol edildi; tablette hero görselinin çok büyümesi düzeltildi. Telefonda gerçek cihazdan bakmak için `crochetsweett-lan` başlatma ayarı (https://0.0.0.0:7262; güvenlik duvarı kuralını kullanıcı kendisi ekler). Admin arama testindeki paralel çalışmaya bağlı sayım kırılganlığı düzeltildi.
- **2026-12-12 (arayüz paketi 3):** Paket fişi (yazdır), adminden yönetilen ana sayfa vitrini (en fazla 3 görsel, kendiliğinden dönmez; `HomeSlides` migration'ı) ve üyeliksiz favoriler (kalp, başlıkta sayaç, Favorilerim sayfası). Ürün sayfasında kalp, "Sepete ekle" ile aynı satırda. Başlık 860–1070 px arasında taşıyordu; menü düğmesine geçiş 1080 px'e çekildi. Tarayıcıda 1100, 1024 ve 375 px kontrol edildi.
- **2026-12-12 (yayın öncesi kontrol):** Tüm vitrin sayfaları tarandı (başlık/açıklama/canonical/hreflang/og, h1 ve başlık sırası, alt metin, görsel boyutları, etiketsiz kontrol, tekrarlanan id, JSON-LD, kontrast, telefonda dokunma alanı ve yatay taşma, CLS). Düzeltilenler: ana sayfada açıklama+canonical yoktu; kategori sayfalarında açıklama yoktu; ana sayfa/tüm ürünler/kategori için paylaşım görseli; puan yıldızları kontrastı (1,7:1 → 3,5:1, #B5770A); logo dokunma alanı 44 px; 404 sayfası (başlık, arama, doğru dil); yayın paketinden geliştirme dosyaları çıkarıldı. Lighthouse kurulu olmadığı için ölçümler tarayıcı üzerinden yapıldı; zaman ölçümleri (LCP) gizli bölmede güvenilir değildi. Canlıya çıkınca PageSpeed Insights ile gerçek ölçüm yapılmalı.
- **2026-12-12 (Cloudinary):** Kullanıcının Cloudinary hesabı bağlandı (bulut adı, API key ve secret geliştirmede `dotnet user-secrets` içinde; repoda yok). Kimlik doğrulandı, adminden vitrin fotoğrafı yüklendi; `crochetsweett/` klasörüne gitti, sitede `f_auto,q_auto` ile 43 KB PNG → 17 KB geldi. Geliştirmede eski `local/...` görseller yerelden gösterilmeye devam eder. Canlıda aynı değerler hosting ortam değişkeni olarak girilecek (`Images__CloudName`, `Images__ApiKey`, `Images__ApiSecret`). Secret sohbete yazıldığı için canlıya çıkmadan Cloudinary panelinden yenilenmesi önerildi.
