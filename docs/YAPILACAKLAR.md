# Yapılacaklar (genel kontrol, 2026-12-26)

Sitenin tamamı (242 adres, telefon ve bilgisayar görünümü, panel, kod) kontrol edildi. Biten madde işaretlenir.
Kim: **K** = kod, **S** = satıcının bilgisi/kararı, **Y** = yayın işi.

## 1. Satıştan önce şart

- [ ] **S** Yasal sayfalarda doldurulmamış işaretler müşteriye görünüyor (`{{SATICI_ADI}}`, `{{VERGI_DAIRESI_NO}}`, `{{KARGO_FIRMASI}}`, `{{IADE_KARGO_KOSULU}}`…).
- [ ] **K** Panelin hazırlık listesi bu işaretleri ve örnek iletişim bilgilerini "tamam" sayıyor; işaret varsa eksik demeli.
- [ ] **S** WhatsApp numarası örnek (0532 123 45 67), e-posta ve Hakkımızda hikâyesi yer tutucu; Hakkımızda fotoğrafı yok (bilgisayarda boş yeşil kutu).
- [ ] **S** Beden, ölçü ve malzeme: ön bilgilendirme formu "ürün sayfasında yer alır" diyor, ürünlerin ölçü alanı boş.
- [ ] **K+S** Renk ve boy seçimi: "sipariş notuna yazın" denen ürünler gerçek seçenekle satılmalı (not alanı ödeme sayfasında kapalı duruyor).
- [ ] **S** Ürün fiyatları, kargo ücretleri ve hazırlık süreleri gerçek değil. 1–3 gün sözü 10 adetlik siparişte de aynı kalıyor.
- [ ] **K** Tek parça ürün için "1 adet var / tükendi" yok; aynı parça birden çok kişiye satılabilir. Satıcının tek parça satıp satmadığına göre karar verilecek.
- [ ] **Y** iyzico (canlı + Multi Currency), hosting, alan adı, SMTP, cron, 2FA. Ödeme sandbox'ta uçtan uca hiç denenmedi.

## 2. Hatalar

- [ ] **K** Ana sayfa başlığı sadece "CrochetSweett" (`Home/Index.cshtml:10` `T[...]` metin değil, `.Value` eksik); Google ve paylaşım başlığı da öyle.
- [ ] **K** Sekme simgesi hazır şablondan kalma; telefon ana ekranı simgesi (`apple-touch-icon`) yok.
- [ ] **K** Posta kodu ABD ve Avrupa'da da boş geçilebiliyor.
- [ ] **K** Bilgisayar menüsünde Atkılar ve Bereler yok (en fazla 4 kategori kuralı); geniş ekranda altısı da sığıyor.
- [ ] **K** SSS ile ürün sayfaları çelişiyor (3–10 gün / 1–3 gün, 30 derece makine / elde yıkama).
- [ ] **K** Önceki denemede görülenler: telefonda sipariş sayfasının yorum bölümü, panelde takip no kutusunun sıkışması, panel oturumu açıkken yorum gönderince 400.

## 3. Müşteri için kolaylık

- [ ] **K** Ürün sayfasında kargo ücreti yazsın (ülkeye göre); yurt dışında gümrük notu ödemeden önce görünsün.
- [ ] **K** Kargo takip numarası bağlantı olsun (sipariş sayfası ve e-posta).
- [ ] **K** İptal ve iade edilen siparişte müşteriye e-posta gitsin.
- [ ] **K** "Siparişimi bul" (sipariş no + e-posta): bağlantıyı kaybeden müşteri siparişine ulaşamıyor.
- [ ] **K** Arama eş anlamlıları ve açıklamayı bilmiyor: şapka, hediye, bebek, scarves, hat, jumper sonuçsuz.
- [ ] **K** Ürün sayfasında kısa iade bilgisi ve bağlantısı.
- [ ] **K** Teslim edilen siparişe yorum daveti e-postası.
- [ ] **S** SSS'ye iade, beden, gümrük ve ödeme soruları.

## 4. Panel

- [ ] **K** Telefonda ürün listesi çok uzun (51 ürün, yaklaşık 20 ekran); küçük kart.
- [ ] **K** Panelden eklenen ürün İngilizce sitede Türkçe çıkıyor (tek dilde giriş kararı); isteğe bağlı İngilizce alanı ya da otomatik çeviri.

## 5. Büyüme

- [ ] **S+K** Etsy yıldızlı satıcı bilgisi ve izin alınmış gerçek müşteri yorumları ana sayfada.
- [ ] **Y** Google Search Console ve çerezsiz ziyaretçi sayımı.
- [ ] **K** Ürün fotoğrafı telefonda da 1400 px iniyor (320 KB'a kadar); ekrana göre boyut.
- [ ] **S** Çoğu üründe tek fotoğraf var; üzerinde/ölçekli ikinci fotoğraf.
