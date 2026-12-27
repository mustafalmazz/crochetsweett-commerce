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

    // Ürün sayfasındaki "Ülkeyi değiştir": üst menüdeki dil ve ülke panelini açar. JS yoksa bağlantı sayfanın başına götürür.
    document.addEventListener('click', function (event) {
        var link = event.target instanceof Element ? event.target.closest('[data-open-preferences]') : null;
        var panel = document.getElementById('preferences');
        if (!link || !panel) {
            return;
        }

        event.preventDefault();
        window.setTimeout(function () { // dışarı tıklama kuralı bu tıklamayla paneli kapatmasın
            panel.open = true;
            panel.scrollIntoView({ block: 'nearest' });
            var select = panel.querySelector('select');
            if (select) { select.focus({ preventScroll: true }); }
        }, 0);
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

    // Tam ekran ürün galerisi (<dialog data-lightbox>). Fotoğrafa tıklayınca o fotoğraftan açılır; kaydırma/oklar/klavye ile
    // gezilir; fotoğrafa dokununca 2,2 kat yakınlaşır, parmakla ya da fareyle gezilir. JS yoksa bağlantı büyük fotoğrafı açar.
    (function () {
        var dialog = document.querySelector('[data-lightbox]');
        if (!dialog || typeof dialog.showModal !== 'function') {
            return;
        }

        var track = dialog.querySelector('[data-lightbox-track]');
        var slides = track.querySelectorAll('.lightbox__slide');
        var count = dialog.querySelector('[data-lightbox-count]');
        var prev = dialog.querySelector('[data-lightbox-prev]');
        var next = dialog.querySelector('[data-lightbox-next]');
        var opener = null;

        function current() {
            return Math.round(track.scrollLeft / Math.max(track.clientWidth, 1));
        }

        function update() {
            var i = current();
            count.textContent = (i + 1) + ' / ' + slides.length;
            if (prev) { prev.disabled = i === 0; }
            if (next) { next.disabled = i === slides.length - 1; }
        }

        function unzoom() {
            dialog.querySelectorAll('.lightbox__slide.is-zoomed').forEach(function (s) { s.classList.remove('is-zoomed'); });
            track.classList.remove('is-locked');
        }

        function go(index, smooth) {
            unzoom();
            var i = Math.max(0, Math.min(slides.length - 1, index));
            track.scrollTo({ left: i * track.clientWidth, behavior: smooth ? 'smooth' : 'instant' });
            update();
        }

        document.addEventListener('click', function (event) {
            var link = event.target instanceof Element ? event.target.closest('[data-lightbox-open]') : null;
            if (!link || event.ctrlKey || event.metaKey || event.shiftKey) {
                return;
            }
            event.preventDefault();
            opener = link;
            document.documentElement.classList.add('has-lightbox');
            dialog.showModal();
            go(parseInt(link.getAttribute('data-lightbox-open'), 10) || 0, false);
        });

        dialog.addEventListener('close', function () {
            unzoom();
            document.documentElement.classList.remove('has-lightbox');
            if (opener) { opener.focus({ preventScroll: true }); }
        });

        dialog.querySelector('[data-lightbox-close]').addEventListener('click', function () { dialog.close(); });
        if (prev) { prev.addEventListener('click', function () { go(current() - 1, true); }); }
        if (next) { next.addEventListener('click', function () { go(current() + 1, true); }); }

        var scrollTimer = 0;
        track.addEventListener('scroll', function () {
            window.clearTimeout(scrollTimer);
            scrollTimer = window.setTimeout(update, 60);
        }, { passive: true });

        dialog.addEventListener('keydown', function (event) {
            if (event.key === 'ArrowLeft') { event.preventDefault(); go(current() - 1, true); }
            if (event.key === 'ArrowRight') { event.preventDefault(); go(current() + 1, true); }
        });

        track.addEventListener('click', function (event) {
            var target = event.target instanceof Element ? event.target : null;
            if (!target) {
                return;
            }
            var slide = target.closest('.lightbox__slide');
            if (target.tagName !== 'IMG') {
                // Fotoğrafın dışındaki boşluğa tıklamak kapatır (yakınken önce uzaklaşır).
                if (slide && slide.classList.contains('is-zoomed')) { unzoom(); } else { dialog.close(); }
                return;
            }
            if (slide.classList.contains('is-zoomed')) {
                unzoom();
                return;
            }
            // Tıklanan nokta yakınlaştıktan sonra ekranın ortasında kalsın.
            var rect = target.getBoundingClientRect();
            var rx = (event.clientX - rect.left) / rect.width;
            var ry = (event.clientY - rect.top) / rect.height;
            var pan = slide.querySelector('.lightbox__pan');
            slide.classList.add('is-zoomed');
            track.classList.add('is-locked');
            pan.scrollLeft = rx * target.offsetWidth - pan.clientWidth / 2;
            pan.scrollTop = ry * target.offsetHeight - pan.clientHeight / 2;
        });

        // Fareyle: yakınken imleç fotoğrafı gezdirir (dokunmatikte parmakla kaydırma zaten çalışır).
        track.addEventListener('mousemove', function (event) {
            var slide = event.target instanceof Element ? event.target.closest('.lightbox__slide.is-zoomed') : null;
            if (!slide) {
                return;
            }
            var pan = slide.querySelector('.lightbox__pan');
            var rect = pan.getBoundingClientRect();
            pan.scrollLeft = ((event.clientX - rect.left) / rect.width) * (pan.scrollWidth - pan.clientWidth);
            pan.scrollTop = ((event.clientY - rect.top) / rect.height) * (pan.scrollHeight - pan.clientHeight);
        });

        window.addEventListener('resize', function () {
            if (dialog.open) { go(current(), false); }
        });
    })();

    // Mini sepet (yan panel): sepete ekleme başarılı olunca (HX-Trigger: cart-added) açılır. Dışına tıklamak, Esc ve
    // "Alışverişe devam et" kapatır.
    (function () {
        var drawer = document.querySelector('[data-drawer]');
        if (!drawer || typeof drawer.showModal !== 'function') {
            return;
        }

        function close() {
            if (!drawer.open || drawer.classList.contains('is-closing')) {
                return;
            }
            drawer.classList.add('is-closing');
            window.setTimeout(function () {
                drawer.classList.remove('is-closing');
                drawer.close();
            }, 220);
        }

        document.body.addEventListener('cart-added', function () {
            if (!drawer.open) {
                document.documentElement.classList.add('has-sheet');
                drawer.showModal();
            }
        });

        drawer.addEventListener('close', function () { document.documentElement.classList.remove('has-sheet'); });
        drawer.addEventListener('cancel', function (event) { event.preventDefault(); close(); });
        drawer.addEventListener('click', function (event) {
            var target = event.target instanceof Element ? event.target : null;
            // Dialog'un kendisine tıklanması = panelin dışındaki karartılmış alan.
            if (target === drawer || (target && target.closest('[data-drawer-close]'))) {
                close();
            }
        });
    })();

    // Telefonda yapışkan alt çubuk: [data-sticky-bar="seçici"] öğesi, seçicinin gösterdiği asıl düğme ekrandayken gizli,
    // ekrandan çıkınca görünür. Sepet gövdesi htmx ile yenilenince yeni çubuk da bağlanır.
    (function () {
        if (!('IntersectionObserver' in window)) {
            return;
        }

        var bound = new WeakSet();

        function syncPrice(bar) {
            var target = bar.querySelector('[data-sticky-price]');
            var source = document.getElementById('price');
            if (target && source) {
                var current = source.querySelector('.price');
                target.textContent = current ? current.textContent.trim() : '';
            }
        }

        function bind(root) {
            root.querySelectorAll('[data-sticky-bar]').forEach(function (bar) {
                if (bound.has(bar)) {
                    return;
                }
                var watched = document.querySelector(bar.getAttribute('data-sticky-bar'));
                if (!watched) {
                    return;
                }
                bound.add(bar);
                bar.hidden = false;
                syncPrice(bar);
                new IntersectionObserver(function (entries) {
                    bar.classList.toggle('is-visible', !entries[0].isIntersecting);
                }).observe(watched);

                var buy = bar.querySelector('[data-sticky-buy]');
                if (buy) {
                    buy.addEventListener('click', function () {
                        var form = watched.form;
                        if (form && !form.checkValidity()) {
                            // Seçilmemiş zorunlu seçenek: formu gösterip tarayıcının uyarısını aç.
                            form.scrollIntoView({ behavior: 'smooth', block: 'center' });
                            form.reportValidity();
                            return;
                        }
                        watched.click();
                    });
                }
            });
        }

        bind(document);
        document.body.addEventListener('htmx:afterSettle', function (event) {
            bind(document);
            var price = document.querySelector('[data-sticky-bar] [data-sticky-price]');
            if (price && event.target instanceof Element && event.target.id === 'price') {
                syncPrice(price.closest('[data-sticky-bar]'));
            }
        });
    })();

    // Ödeme formu: ülke değişince şehir ve eyalet alanı yazıdan listeye dönebilir. Tarayıcının doldurduğu ya da müşterinin
    // yazdığı değer listede varsa seçili gelir.
    (function () {
        var typed = {};

        function plain(text) {
            return text.trim().replace(/ı/g, 'i').normalize('NFD').replace(/[\u0300-\u036f]/g, '').toLowerCase();
        }

        document.addEventListener('htmx:oobBeforeSwap', function (event) {
            var field = event.detail.target;
            if (field instanceof Element && (field.id === 'city-field' || field.id === 'region-field')) {
                var input = field.querySelector('.input');
                typed[field.id] = input ? input.value : '';
            }
        });
        document.addEventListener('htmx:afterSettle', function () {
            Object.keys(typed).forEach(function (id) {
                var value = plain(typed[id]);
                delete typed[id];
                var select = document.querySelector('#' + id + ' .select');
                var match = value && select && Array.prototype.find.call(select.options, function (option) {
                    return option.value && (plain(option.value) === value || plain(option.text) === value);
                });
                if (match) {
                    select.value = match.value;
                    select.dispatchEvent(new Event('change', { bubbles: true }));
                }
            });
        });
    })();

    // Arama paneli (<dialog data-search>): başlıktaki büyüteç açar (JS yoksa arama sayfasına gider).
    (function () {
        var panel = document.querySelector('[data-search]');
        if (!panel || typeof panel.showModal !== 'function') {
            return;
        }

        var input = panel.querySelector('input[name="q"]');
        document.addEventListener('click', function (event) {
            var link = event.target instanceof Element ? event.target.closest('[data-search-open]') : null;
            if (!link || event.ctrlKey || event.metaKey) {
                return;
            }
            event.preventDefault();
            document.documentElement.classList.add('has-sheet');
            panel.showModal();
            input.focus();
            input.select();
        });
        panel.addEventListener('close', function () { document.documentElement.classList.remove('has-sheet'); });
        panel.addEventListener('click', function (event) {
            var target = event.target instanceof Element ? event.target : null;
            if (target === panel || (target && target.closest('[data-search-close]'))) {
                panel.close();
            }
        });
    })();

    // Ürün sayfası: seçilen rengin adı başlıkta ("Renk: Böğürtlen").
    document.addEventListener('change', function (event) {
        var input = event.target instanceof HTMLInputElement && event.target.hasAttribute('data-label') ? event.target : null;
        if (!input) {
            return;
        }
        var picked = document.querySelector('[data-picked="' + input.name + '"]');
        if (picked) {
            picked.textContent = ': ' + input.getAttribute('data-label');
        }
    });

    // Seçince gönderilen GET formları (ürün sıralaması). Boş değer adrese yazılmaz (varsayılan sıra temiz adres).
    document.addEventListener('change', function (event) {
        var select = event.target instanceof HTMLSelectElement && event.target.hasAttribute('data-autosubmit') ? event.target : null;
        if (!select || !select.form) {
            return;
        }
        var url = new URL(select.form.action, window.location.href);
        if (select.value) {
            url.searchParams.set(select.name, select.value);
        } else {
            url.searchParams.delete(select.name);
        }
        window.location.assign(url.toString());
    });

    // Favoriler: ürün kimlikleri "cs_fav" çerezinde (en son eklenen önde, en fazla 60). Sunucu sadece favoriler
    // sayfasını çizerken okur; kalp durumları ve sayaç burada çerezden boyanır.
    var FAV_COOKIE = 'cs_fav';
    var FAV_MAX = 60;

    function favRead() {
        var match = document.cookie.match(/(?:^|;\s*)cs_fav=([^;]*)/);
        return match ? match[1].split('.').filter(function (id) { return /^[1-9][0-9]{0,9}$/.test(id); }) : [];
    }

    function favWrite(ids) {
        document.cookie = FAV_COOKIE + '=' + ids.slice(0, FAV_MAX).join('.') + '; path=/; max-age=31536000; samesite=lax'
            + (location.protocol === 'https:' ? '; secure' : '');
    }

    function favSync() {
        var ids = favRead();
        document.querySelectorAll('[data-fav]').forEach(function (button) {
            var on = ids.indexOf(button.getAttribute('data-fav')) !== -1;
            button.setAttribute('aria-pressed', on ? 'true' : 'false');
            button.title = button.getAttribute(on ? 'data-title-on' : 'data-title-off') || '';
            button.hidden = false;
        });
        document.querySelectorAll('[data-fav-count]').forEach(function (badge) {
            badge.textContent = String(ids.length);
            badge.hidden = ids.length === 0;
        });
    }

    document.addEventListener('click', function (event) {
        var button = event.target instanceof Element ? event.target.closest('[data-fav]') : null;
        if (!button) {
            return;
        }

        event.preventDefault();
        var id = button.getAttribute('data-fav');
        var ids = favRead().filter(function (x) { return x !== id; });
        var adding = button.getAttribute('aria-pressed') !== 'true';
        if (adding) { ids.unshift(id); }
        favWrite(ids);
        favSync();

        // Eklerken kalp iplikle çizilir gibi dolar (CSS; hareket azaltmada yok). Çıkarırken animasyon olmaz.
        button.classList.remove('is-stitching');
        if (adding) {
            void button.offsetWidth;
            button.classList.add('is-stitching');
            window.setTimeout(function () { button.classList.remove('is-stitching'); }, 1000);
        }

        // Favoriler sayfasında kaldırılan kart listeden çıkar; liste boşalınca boş durum görünür.
        var page = button.closest('[data-fav-page]');
        if (page && !adding) {
            var card = button.closest('[data-fav-card]');
            if (card) { card.remove(); }
            if (!page.querySelector('[data-fav-card]')) {
                page.hidden = true;
                var empty = document.querySelector('[data-fav-empty]');
                if (empty) { empty.hidden = false; }
            }
        }
    });

    favSync();
    document.addEventListener('htmx:afterSwap', favSync);

    // Ana sayfa vitrini: oklar ve noktalar; kendiliğinden dönmez. Görünmeyen görsellerin düğmesi sekme sırasından çıkar.
    document.querySelectorAll('[data-showcase]').forEach(function (root) {
        var track = root.querySelector('[data-showcase-track]');
        var slides = track ? track.children : [];
        if (slides.length < 2) {
            return;
        }

        var dots = root.querySelectorAll('[data-showcase-dot]');
        var prev = root.querySelector('[data-showcase-prev]');
        var next = root.querySelector('[data-showcase-next]');

        function current() {
            return Math.round(track.scrollLeft / Math.max(track.clientWidth, 1));
        }

        function sync() {
            var i = current();
            dots.forEach(function (dot, index) {
                if (index === i) { dot.setAttribute('aria-current', 'true'); } else { dot.removeAttribute('aria-current'); }
            });
            Array.prototype.forEach.call(slides, function (slide, index) {
                slide.querySelectorAll('[data-showcase-link]').forEach(function (link) {
                    if (index === i) { link.removeAttribute('tabindex'); } else { link.setAttribute('tabindex', '-1'); }
                });
            });
            if (prev) { prev.disabled = i === 0; }
            if (next) { next.disabled = i === slides.length - 1; }
        }

        function go(index) {
            var i = Math.max(0, Math.min(slides.length - 1, index));
            track.scrollTo({ left: i * track.clientWidth });
        }

        var timer = 0;
        track.addEventListener('scroll', function () {
            window.clearTimeout(timer);
            timer = window.setTimeout(sync, 80);
        }, { passive: true });
        if (prev) { prev.addEventListener('click', function () { go(current() - 1); }); }
        if (next) { next.addEventListener('click', function () { go(current() + 1); }); }
        dots.forEach(function (dot) {
            dot.addEventListener('click', function (event) {
                event.preventDefault(); // sayfa dikey kaymasın
                go(parseInt(dot.getAttribute('data-showcase-dot'), 10) || 0);
            });
        });
        track.addEventListener('keydown', function (event) {
            if (event.key === 'ArrowLeft') { event.preventDefault(); go(current() - 1); }
            if (event.key === 'ArrowRight') { event.preventDefault(); go(current() + 1); }
        });
        sync();
    });

    // Alpine bileşenleri. CSP build'de x-data yalnızca burada kayıtlı adlarla çalışır (ifade değerlendirmesi yok).
    document.addEventListener('alpine:init', function () {
        // Örnek: Alpine.data('quantity', function () { return { qty: 1, inc: function () { this.qty++; } }; });
    });

    // Yumuşak yüklenme: fotoğraf inene kadar arkadaki küçük bulanık ön izleme görünür, sonra fotoğraf belirir.
    // Gizleyen sınıfı sadece bu kod ekler; JS yoksa fotoğraf her zaman görünür.
    function softLoad(root) {
        root.querySelectorAll('.frame__blur:not([data-soft])').forEach(function (blur) {
            blur.setAttribute('data-soft', '');
            var photo = blur.nextElementSibling;
            if (!(photo instanceof HTMLImageElement)) {
                return;
            }
            var done = function () {
                photo.classList.remove('is-loading');
                window.setTimeout(function () { blur.classList.add('is-done'); }, 500);
            };
            if (photo.complete) {
                blur.classList.add('is-done');
                return;
            }
            if (photo.getAttribute('fetchpriority') !== 'high') {
                photo.classList.add('is-loading');
            }
            photo.addEventListener('load', done, { once: true });
            photo.addEventListener('error', done, { once: true });
        });
    }
    softLoad(document);
    document.addEventListener('htmx:afterSettle', function () { softLoad(document); });

    // Ücretsiz kargo çubuğu: tutar değişince örgü eski boyundan yenisine ilmek ilmek uzar (ya da sökülür). Çubuk JS'siz de
    // doğru boydadır. Son boy sekme kapanana kadar hatırlanır; değişmediyse çubuk oynamaz.
    function knitBars() {
        var bars = document.querySelectorAll('[data-knit-bar]:not([data-knit-seen])');
        if (!bars.length) {
            return;
        }
        var last = 0;
        try { last = Number(window.sessionStorage.getItem('cs_knit')) || 0; } catch { /* depolama kapalı olabilir */ }
        var now = last;
        bars.forEach(function (bar) {
            bar.setAttribute('data-knit-seen', '');
            bar.setAttribute('data-knit-from', String(last)); // yarn-art.js: örgü uzuyor mu, sökülüyor mu
            now = Number(bar.getAttribute('data-knit-bar'));
            var wool = bar.querySelector('.knit-bar__wool');
            if (now === last || !wool.animate || window.matchMedia('(prefers-reduced-motion: reduce)').matches) {
                return;
            }
            wool.animate([{ width: last + '%' }, { width: now + '%' }],
                { duration: 350 + Math.abs(now - last) * 8, delay: 250, fill: 'backwards', easing: 'steps(' + Math.max(4, Math.round(Math.abs(now - last) / 4)) + ')' });
        });
        try { window.sessionStorage.setItem('cs_knit', String(now)); } catch { /* depolama kapalı olabilir */ }
    }
    knitBars();
    document.addEventListener('htmx:afterSettle', knitBars);

    // Kargo çubuğu ya da boş sepet göründüğünde yün çizimleri bir kez yüklenir; yüklenmezse düz çizimler kalır.
    var self = document.currentScript, yarnAsked = false;
    function yarnArt() {
        if (yarnAsked || !self || !document.querySelector('.knit-bar, .yarn-roll')) {
            return;
        }
        yarnAsked = true;
        [self.getAttribute('data-yarn'), self.getAttribute('data-yarn-art')].forEach(function (src) {
            var script = document.createElement('script');
            script.src = src;
            script.async = false; // sırayla çalışsınlar
            document.head.appendChild(script);
        });
    }
    yarnArt();
    document.addEventListener('htmx:afterSettle', yarnArt);

    // Ürün galerisi: küçük resimler şeridi kaydırır (adres ve geçmiş değişmez), görünen fotoğrafın küçüğü işaretlenir,
    // fareyle üzerine gelince fotoğraf imlecin olduğu yerden yakınlaşır.
    (function () {
        var strip = document.querySelector('[data-gallery]');
        if (!strip) {
            return;
        }
        var slides = Array.prototype.slice.call(strip.querySelectorAll('.gallery__slide'));
        var thumbs = Array.prototype.slice.call(document.querySelectorAll('.gallery__thumb'));

        function mark(index) {
            thumbs.forEach(function (thumb, i) {
                if (i === index) {
                    thumb.setAttribute('aria-current', 'true');
                } else {
                    thumb.removeAttribute('aria-current');
                }
            });
        }

        thumbs.forEach(function (thumb, i) {
            thumb.addEventListener('click', function (event) {
                if (!slides[i] || event.ctrlKey || event.metaKey) {
                    return;
                }
                event.preventDefault();
                strip.scrollBy({ left: slides[i].getBoundingClientRect().left - strip.getBoundingClientRect().left });
            });
        });

        if (thumbs.length > 0) {
            mark(0);
            if ('IntersectionObserver' in window) {
                var observer = new IntersectionObserver(function (entries) {
                    entries.forEach(function (entry) {
                        if (entry.isIntersecting) {
                            mark(slides.indexOf(entry.target));
                        }
                    });
                }, { root: strip, threshold: 0.6 });
                slides.forEach(function (slide) { observer.observe(slide); });
            }
        }

        slides.forEach(function (slide) {
            var photo = slide.querySelector('.gallery__photo');
            if (!photo) {
                return;
            }
            slide.addEventListener('pointermove', function (event) {
                if (event.pointerType !== 'mouse') {
                    return;
                }
                var box = slide.getBoundingClientRect();
                photo.style.transformOrigin = ((event.clientX - box.left) / box.width * 100) + '% ' + ((event.clientY - box.top) / box.height * 100) + '%';
                slide.classList.add('is-zooming');
            });
            slide.addEventListener('pointerleave', function () { slide.classList.remove('is-zooming'); });
        });
    })();

    // Sayfa geçişi: tıklanan ürün kartının fotoğrafı ürün sayfasındaki büyük fotoğrafa dönüşür (destekleyen tarayıcıda).
    // Aynı ad sayfada tek öğede olabilir; bu yüzden ad sadece ayrılırken, sadece gidilen ürünün kartına verilir.
    (function () {
        var named = [];
        function name(element, value) {
            element.style.viewTransitionName = value;
            named.push(element);
        }
        window.addEventListener('pageswap', function (event) {
            named.forEach(function (element) { element.style.viewTransitionName = ''; });
            named = [];
            var target = event.viewTransition && event.activation && event.activation.entry && event.activation.entry.url;
            if (!target) {
                return;
            }
            var path = new URL(target).pathname;
            var card = Array.prototype.find.call(document.querySelectorAll('a.product-card'), function (link) {
                var box = link.getBoundingClientRect();
                return link.pathname === path && box.bottom > 0 && box.top < window.innerHeight;
            });
            var frame = card && card.querySelector('.frame');
            if (!frame) {
                return;
            }
            var gallery = document.querySelector('.gallery__slide');
            if (gallery) {
                name(gallery, 'none');
            }
            name(frame, 'product-photo');
        });
    })();
})();
