# CrochetSweett: Yayına alma rehberi

Bu rehber siteyi Windows paylaşımlı hostinge (Plesk panelli, ASP.NET Core destekli) ilk kez yüklemek ve sonra güncellemek içindir.
Panel adları firmaya göre biraz değişebilir; adımlar aynıdır.

Yayından sonra admin panelinin ana sayfasındaki **"Yayına hazırlık"** listesi neyin eksik kaldığını gösterir. Hepsi ✓ olunca site satışa hazırdır.

---

## 1. Hosting'den önce hazır olması gerekenler

| Ne | Nereden | Not |
|---|---|---|
| Hosting paketi | Hosting firması | ASP.NET Core 10 (Hosting Bundle), MSSQL veritabanı (≥1 GB), ücretsiz SSL, zamanlanmış görev (cron), günlük yedek. Sunucu Türkiye ya da AB'de olmalı (KVKK). |
| Alan adı | Alan adı firması | Hosting'e yönlendirilir; SSL (https) açılır. |
| iyzico canlı hesap | iyzico üye işyeri başvurusu | Onaydan sonra panelden **canlı** API anahtarı ve güvenlik anahtarı alınır. Döviz (USD/EUR) için **Multi Currency** eklentisi açtırılır. |
| Cloudinary hesabı | cloudinary.com (ücretsiz plan yeter) | Panelden Cloud name, API key, API secret alınır. |
| Yasal metinler | Avukat / mali müşavir | Ön bilgilendirme formu, mesafeli satış sözleşmesi, iade koşulları, KVKK aydınlatma metni, çerez politikası (Türkçe + İngilizce). |

---

## 2. Veritabanı

1. Hosting panelinde **Veritabanları → Yeni veritabanı (MSSQL)** oluşturun. Bir veritabanı kullanıcısı ve güçlü bir şifre belirleyin.
2. Panelin verdiği bağlantı bilgisinden bağlantı cümlesini (connection string) hazırlayın:

   ```
   Server=SUNUCU_ADI;Database=VERITABANI_ADI;User Id=KULLANICI;Password=ŞİFRE;TrustServerCertificate=True;
   ```

Tablolar elle oluşturulmaz: uygulama ilk açılışta kendisi kurar (migration), sonraki güncellemelerde de kendisi günceller.

---

## 3. Uygulamayı paketleme

Kendi bilgisayarınızda, proje klasöründe:

```powershell
dotnet publish src/CrochetSweett.Web -c Release -o publish
```

`publish` klasörünün **içeriği** hosting'e yüklenecek olan her şeydir.

---

## 4. Yükleme

1. Hosting panelinde sitenin kök klasörünü (genelde `httpdocs`) açın.
2. `publish` klasörünün içeriğini buraya yükleyin (Dosya yöneticisi, FTP ya da Web Deploy).
3. Sitenin uygulama havuzu kullanıcısına `App_Data` klasöründe **yazma izni** verin (yoksa klasörü oluşturun). Günlükler (`App_Data/logs`) ve oturum şifreleme anahtarları (`App_Data/keys`) buraya yazılır.
4. Panelde varsa **uygulama havuzu boşta kalma zaman aşımını** kapatın ya da en yükseğe alın (site uyuduğunda ilk ziyaretçi birkaç saniye bekler).

---

## 5. Gizli ayarlar

Gizli bilgiler (şifreler, anahtarlar) **asla** repoya ya da `appsettings.json`'a yazılmaz. Hosting'de ortam değişkeni olarak girilir.
Plesk'te bunun en kolay yolu, sunucudaki `web.config` dosyasında `aspNetCore` satırının içine eklemektir (bu dosya sadece sunucuda durur):

```xml
<aspNetCore processPath="dotnet" arguments=".\CrochetSweett.Web.dll" stdoutLogEnabled="false" hostingModel="inprocess">
  <environmentVariables>
    <environmentVariable name="ASPNETCORE_ENVIRONMENT" value="Production" />
    <environmentVariable name="ConnectionStrings__Default" value="(2. adımdaki bağlantı cümlesi)" />
    <environmentVariable name="Site__PublicBaseUrl" value="https://alanadiniz.com" />
    <environmentVariable name="Admin__Email" value="admin e-posta adresi" />
    <environmentVariable name="Admin__InitialPassword" value="ilk giriş şifresi (en az 12 karakter)" />
    <environmentVariable name="Iyzico__ApiKey" value="canlı API anahtarı" />
    <environmentVariable name="Iyzico__SecretKey" value="canlı güvenlik anahtarı" />
    <environmentVariable name="Images__CloudName" value="Cloudinary cloud name" />
    <environmentVariable name="Images__ApiKey" value="Cloudinary API key" />
    <environmentVariable name="Images__ApiSecret" value="Cloudinary API secret" />
    <environmentVariable name="Jobs__Key" value="en az 32 karakterlik rastgele bir anahtar" />
    <environmentVariable name="Email__Host" value="SMTP sunucusu (ör. mail.alanadiniz.com ya da smtp-relay.brevo.com)" />
    <environmentVariable name="Email__Port" value="587" />
    <environmentVariable name="Email__UserName" value="SMTP kullanıcı adı" />
    <environmentVariable name="Email__Password" value="SMTP şifresi" />
    <environmentVariable name="Email__FromAddress" value="siparis@alanadiniz.com" />
  </environmentVariables>
</aspNetCore>
```

| Ayar | Ne işe yarar |
|---|---|
| `Site__PublicBaseUrl` | Sitenin tam adresi, sonunda `/` olmadan. Arama motorları, paylaşım bağlantıları ve site haritası bunu kullanır. |
| `Admin__Email` / `Admin__InitialPassword` | Veritabanında hiç kullanıcı yokken ilk admin hesabını oluşturur. **İlk girişten sonra `Admin__InitialPassword` satırını silin.** |
| `Iyzico__*` | Canlı ödeme. Canlı adres (`https://api.iyzipay.com`) uygulamada hazır. Canlı sunucuda geçici olarak sandbox ile denemek isterseniz `Iyzico__BaseUrl` = `https://sandbox-api.iyzipay.com` ekleyin ve sandbox anahtarlarını girin; denemeden sonra kaldırın. |
| `Images__*` | Ürün görselleri Cloudinary'de saklanır. |
| `Email__*` | Müşteri e-postaları (sipariş onayı, hazırlanıyor, kargo, özel sipariş teklifi) ve size gelen bildirimler (yeni sipariş, mesaj, talep, yorum). Hosting'in kendi e-posta hesabının SMTP bilgileri ya da Brevo/Mailgun gibi bir servis kullanılabilir. `FromAddress` alan adınızdan olmalı; alan adının DNS'ine e-posta servisinin verdiği **SPF ve DKIM** kayıtlarını ekleyin, yoksa e-postalar istenmeyen klasörüne düşer. Bildirimler admin > Site içeriği'ndeki iletişim e-postasına gider (farklı bir adres için `Email__SellerAddress`). Ayar yokken e-postalar kaybolmaz, sırada bekler; ayar girilince gönderilir. Admin > E-postalar'dan deneme e-postası gönderip kontrol edin. |
| `Jobs__Key` | Zamanlanmış bakım adresinin şifresi (6. adım). Rastgele üretmek için PowerShell: `-join ((48..57)+(65..90)+(97..122) \| Get-Random -Count 40 \| % {[char]$_})` |

Kaydettikten sonra site kendiliğinden yeniden başlar.

---

## 6. Zamanlanmış bakım (cron)

Hosting panelinde **Zamanlanmış görevler → Yeni görev → "URL'yi çağır"** seçin:

- Adres: `https://alanadiniz.com/jobs/maintenance?key=JOBS_KEY_DEĞERİ`
- Sıklık: **saatte bir**

Bu görev her çalıştığında:
- Müşterinin ödeme sonrası siteye dönmediği (tarayıcıyı kapattığı) ödemeleri iyzico'ya sorup siparişi "Ödendi" yapar.
- iyzico incelemesinden çıkan ödemeleri sonuçlandırır.
- 3 gün içinde ödenmeyen siparişleri iptal eder.
- 30 gündür dokunulmayan sepetleri siler.
- Gönderilemeyen e-postaları tekrar dener (e-postalar normalde işlem anında gider; SMTP o an cevap vermezse burada tekrar denenir).

Anahtar yanlışsa adres "bulunamadı" der; doğruysa kısa bir özet döner (kaç ödeme onaylandı vb.).

---

## 7. İlk açılış ve kontroller

1. `https://alanadiniz.com/health` → **Healthy** yazmalı (veritabanı bağlantısı çalışıyor demektir).
2. `https://alanadiniz.com/admin` → e-posta ve ilk şifreyle giriş yapın.
3. Hemen **Güvenlik → İki adımlı doğrulama**yı açın, kurtarma kodlarını güvenli bir yere kaydedin.
4. `web.config`'ten `Admin__InitialPassword` satırını silin.
5. Panel ana sayfasındaki **Yayına hazırlık** listesindeki eksikleri tamamlayın:
   - Yasal metinler (admin → Yasal metinler)
   - Kargo ücretleri (admin → Kargo): örnek ücretleri gerçekleriyle değiştirip her bölgede bir kez **Kaydet**
   - Ürünler: en az bir ürün yayında
6. **Gerçek bir deneme siparişi** verin (küçük tutarlı bir ürünle, kendi kartınızla). Sipariş admin'de "Hazırlanacak" listesine düşmeli. Sonra iyzico panelinden iade edin.

---

## 8. Güncelleme (yeni sürüm yükleme)

1. Hosting panelinden **veritabanı yedeği** alın.
2. 3. adımdaki gibi yeniden paketleyin.
3. Sitenin kök klasörüne `app_offline.htm` adlı bir dosya yükleyin (site birkaç saniyeliğine "bakımda" sayfası gösterir ve dosyalar kilitlenmez).
4. `publish` içeriğini yükleyin. **`web.config`'in üzerine yazmayın** (gizli ayarlar oradadır) ve `App_Data` klasörünü silmeyin.
5. `app_offline.htm`'yi silin. Veritabanı değişiklikleri ilk açılışta kendiliğinden uygulanır.
6. `/health` ve bir ürün sayfasını kontrol edin.

---

## 9. Sorun olursa

- **Önce admin > Kayıtlar:** kim, ne zaman, neyi değiştirdi; ödeme ve e-posta sorunları, hatalı girişler, beklenmeyen hatalar. "Sadece dikkat gerektirenler" ile süzün.
- **Teknik günlük:** `App_Data/logs/log-TARİH.txt` (14 gün). Kaydın ayrıntısındaki **Takip no**yu bu dosyada aratınca aynı isteğin tüm satırları bulunur. Ödeme sorunlarında "iyzico" kelimesini arayın.
- **"500" hatası, site hiç açılmıyor:** genelde bağlantı cümlesi ya da eksik ayar. Geçici olarak `web.config`'te `stdoutLogEnabled="true"` yapıp `logs` klasörüne bakın, sonra tekrar `false` yapın.
- **Ödeme sayfasına gidilmiyor:** admin paneli "Yayına hazırlık"ta iyzico satırına bakın; anahtarlar ya da canlı/sandbox adresi yanlış olabilir.
- **Admin oturumu sık düşüyor:** `App_Data` yazma izni eksik olabilir (oturum anahtarları kaydedilemiyor).
