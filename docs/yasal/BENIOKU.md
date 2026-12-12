# Yasal metin taslakları

Bu klasördeki 10 dosya (5 metin × TR/EN), admin > Yasal metinler ekranına girilecek metinlerin **taslağıdır**.
Avukat tarafından hazırlanmamıştır; mevzuatın (6502 sayılı Kanun, Mesafeli Sözleşmeler Yönetmeliği, 6698 sayılı KVKK)
istediği başlıklara ve sitenin gerçek çalışmasına (kod, 2026-12-12) göre yazılmıştır. Hukuki danışmanlık yerine geçmez;
iş büyüdüğünde bir kez avukata kontrol ettirilmesi önerilir.

Biçim: düz metin. `# ` başlık, `## ` alt başlık, `- ` madde, boş satır paragraf (HTML yok).

| Dosya | Admin'deki metin |
|---|---|
| `on-bilgilendirme.*.txt` | Ön Bilgilendirme Formu |
| `mesafeli-satis.*.txt` | Mesafeli Satış Sözleşmesi |
| `iade.*.txt` | İade ve Değişim |
| `kvkk.*.txt` | KVKK Aydınlatma Metni |
| `cerez.*.txt` | Çerez Politikası |

## Doldurulacak yerler

| İşaret | Ne yazılacak |
|---|---|
| `{{SATICI_ADI}}` | Satıcının adı soyadı ya da şirket unvanı |
| `{{SATICI_ADRESI}}` | Açık adres (fatura/iş adresi) |
| `{{SATICI_TELEFONU}}` | Telefon |
| `{{SATICI_EPOSTASI}}` | Müşterilerin yazacağı e-posta |
| `{{VERGI_DAIRESI_NO}}` | Vergi dairesi ve numarası (esnaf muafiyetinde muafiyet belgesi bilgisi; mali müşavire sorulacak) |
| `{{MERSIS_NO}}` | Şirketse MERSİS no; şahıs/esnaf muafiyetinde satır silinir |
| `{{SITE_ADRESI}}` | Alan adı (ör. www.crochetsweett.com) |
| `{{KARGO_FIRMASI}}` | Kargo firması (Türkiye içi / yurt dışı farklıysa ikisi) |
| `{{HOSTING_FIRMASI}}` | Hosting firması ve sunucunun ülkesi |
| `{{IADE_KARGO_KOSULU}}` / `{{IADE_KARGO_KOSULU_EN}}` | İade kargo koşulu (aşağıdaki karara göre) |

## Karar bekleyenler

1. **İade kargo ücreti.** Yönetmeliğe göre satıcı ön bilgilendirmede iade için bir taşıyıcı belirtmemişse tüketiciden iade
   masrafı istenemez; belirtilen taşıyıcıyla iade edildiğinde de masraf tüketiciden istenemez (Yönetmelik'in cayma
   hakkı ve iade masraflarına ilişkin hükümleri güncel metinden kontrol edilmeli). Bu yüzden Türkiye içi iadede "müşteri öder" demek büyük ihtimalle mümkün değil.
   Önerilen metin:
   - TR: "Türkiye içinden iadeler {{KARGO_FIRMASI}} anlaşmalı iade koduyla ücretsizdir; kodu size e-postayla göndeririz. Yurt dışından yapılan iadelerin kargo ücreti alıcıya aittir."
   - EN: "Returns from within Türkiye are free with our {{KARGO_FIRMASI}} return code, which we email to you. For returns from outside Türkiye, the return shipping cost is paid by the buyer."
   Yurt dışı iadesinde masrafın alıcıya yüklenebilmesi de kesin değil; risk düşük ama not edilmeli.
2. **Özel siparişte cayma hakkı yok** (Yönetmelik m. 15/ç): taslakta böyle yazıldı; kullanıcı onayı bekleniyor.

## Açık noktalar (yayından önce)

- **ETBİS kaydı:** e-ticaret siteleri Ticaret Bakanlığı'nın ETBİS sistemine kayıt olur (e-Devlet, ücretsiz).
- **VERBİS:** küçük işletmeler çoğu durumda muaf; e-Devlet'te ya da KVKK Kurumu sitesinde kontrol edilmeli.
- **Yurt dışına veri aktarımı (Cloudinary ABD, Brevo Fransa):** KVKK m. 9 (2024 değişikliği) standart sözleşme ve
  Kuruma bildirim gibi usuller öngörüyor. Bu iki firmanın veri işleme sözleşmeleri (DPA) ve standart sözleşme
  gerekliliği kontrol edilmeli.
- **Kalıcı veri saklayıcısı:** sipariş onay e-postasında sipariş özeti + sözleşme bağlantıları var. Metnin tamamının
  (ör. PDF eki) gönderilmesi daha sağlam olur; gerekirse eklenir.
- **Saklama süreleri:** iletişim mesajları ve özel sipariş talepleri için "en fazla 2 yıl" yazıldı; otomatik silme
  henüz yok (bakım işine eklenebilir ya da satıcı elle siler).
- Ödeme sayfasındaki onay metni ve KVKK notu bu sayfalara bağlanıyor; metin başlıkları değişirse kontrol edilmeli.
