// CrochetSweett istemci betiği.
// CSP sıkı: inline script/on*="" yok, eval yok. Tüm davranış burada veya vendored kütüphanelerde.
// Yükleme sırası (layout): htmx → site.js → Alpine (CSP build). Hepsi defer; Alpine bu dosyadan sonra başlar.
(function () {
    'use strict';

    // htmx POST/PUT/DELETE isteklerine antiforgery token'ı ekle (ASP.NET Core varsayılan başlık adı).
    document.addEventListener('htmx:configRequest', function (event) {
        var meta = document.querySelector('meta[name="csrf-token"]');
        if (meta && event.detail.verb !== 'get') {
            event.detail.headers['RequestVerificationToken'] = meta.content;
        }
    });

    // <details class="disclosure"> açılır panelleri: dışarı tıklayınca ve Esc ile kapanır, aynı anda tek panel açık.
    function closeDisclosures(except) {
        document.querySelectorAll('details.disclosure[open]').forEach(function (d) {
            if (d !== except) {
                d.removeAttribute('open');
            }
        });
    }

    document.addEventListener('click', function (event) {
        var owner = event.target instanceof Element ? event.target.closest('details.disclosure') : null;
        closeDisclosures(owner);
    });

    document.addEventListener('keydown', function (event) {
        if (event.key !== 'Escape') {
            return;
        }
        var open = document.querySelector('details.disclosure[open]');
        if (open) {
            open.removeAttribute('open');
            var summary = open.querySelector('summary');
            if (summary) {
                summary.focus();
            }
        }
    });

    // Adet seçici (ürün sayfası): [data-stepper] içindeki -/+ düğmeleri sayı alanını min/max içinde değiştirir.
    // JS yoksa alan elle yazılabilir; sunucu adedi yine sınırlar.
    document.addEventListener('click', function (event) {
        var button = event.target instanceof Element ? event.target.closest('[data-stepper] [data-step]') : null;
        if (!button) {
            return;
        }
        var input = button.closest('[data-stepper]').querySelector('input[type="number"]');
        if (!input) {
            return;
        }
        var min = parseInt(input.min, 10) || 1;
        var max = parseInt(input.max, 10) || 99;
        var next = (parseInt(input.value, 10) || min) + parseInt(button.getAttribute('data-step'), 10);
        input.value = String(Math.min(max, Math.max(min, next)));
    });

    // Alpine bileşenleri. CSP build'de x-data yalnızca burada kayıtlı adlarla çalışır (ifade değerlendirmesi yok).
    document.addEventListener('alpine:init', function () {
        // Örnek: Alpine.data('quantity', function () { return { qty: 1, inc: function () { this.qty++; } }; });
    });
})();
