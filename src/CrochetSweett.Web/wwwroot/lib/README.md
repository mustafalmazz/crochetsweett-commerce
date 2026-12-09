# Üçüncü taraf istemci dosyaları

CDN kullanılmaz (CSP `script-src 'self'`, `font-src 'self'`; KVKK). Dosyalar npm registry'den `npm pack` ile indirildi (npm integrity doğrulaması), dosya adında sürüm var.
Güncellerken: yeni sürümü aynı yolla indir, dosya adını ve bu tabloyu güncelle, eski dosyayı sil.

| Dosya | Paket | Sürüm | Lisans |
|---|---|---|---|
| `lib/htmx/htmx-2.0.11.min.js` | htmx.org | 2.0.11 | 0BSD (`lib/htmx/LICENSE`) |
| `lib/alpinejs-csp/alpine-csp-3.17.6.min.js` | @alpinejs/csp (CSP build: ifadeler `Alpine.data` ile tanımlanır) | 3.17.6 | MIT |
| `fonts/figtree-latin*-wght-normal.woff2` | @fontsource-variable/figtree | 5.3.1 | OFL-1.1 (`fonts/LICENSE-figtree.txt`) |
| `fonts/bricolage-grotesque-latin*-wght-normal.woff2` | @fontsource-variable/bricolage-grotesque | 5.3.1 | OFL-1.1 (`fonts/LICENSE-bricolage-grotesque.txt`) |
