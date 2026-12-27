// Admin istemci betiği. CSP sıkı: inline script yok; davranış burada.
(function () {
    'use strict';

    // [data-copy="#hedef"] düğmesi: hedef alanın değerini panoya kopyalar, kısa süre "Kopyalandı" yazar.
    // Pano izni yoksa alan seçili kalır (Ctrl+C ile kopyalanabilir).
    document.addEventListener('click', function (event) {
        var button = event.target instanceof Element ? event.target.closest('[data-copy]') : null;
        if (!button) {
            return;
        }

        var target = document.querySelector(button.getAttribute('data-copy'));
        if (!target) {
            return;
        }

        target.focus();
        target.select();
        var label = button.textContent;
        var done = function () {
            button.textContent = button.getAttribute('data-copied') || label;
            window.setTimeout(function () { button.textContent = label; }, 2000);
        };

        if (navigator.clipboard && window.isSecureContext) {
            navigator.clipboard.writeText(target.value).then(done, function () { /* seçili kalır */ });
        }
    });

    // Telefon alt menüsü "Daha fazla": native <dialog> (Esc, odak tuzağı, arka plan kilidi tarayıcıdan gelir).
    // Panel dışına dokunma kapatır; kapanınca odak açan sekmeye döner. Geniş ekrana geçilirse panel kapanır.
    var more = document.getElementById('admin-more');
    if (more && typeof more.showModal === 'function') {
        var opener = null;
        var wide = window.matchMedia('(min-width: 901px)');
        var closeMore = function () { if (more.open) { more.close(); } };

        document.addEventListener('click', function (event) {
            var target = event.target instanceof Element ? event.target : null;
            if (!target) {
                return;
            }

            var open = target.closest('[data-more-open]');
            if (open) {
                opener = open;
                open.setAttribute('aria-expanded', 'true');
                more.showModal();
            } else if (target.closest('[data-more-close]') || target === more) {
                // target === more: yarı saydam arka plana (::backdrop) dokunuldu
                closeMore();
            }
        });

        more.addEventListener('close', function () {
            if (opener) {
                opener.setAttribute('aria-expanded', 'false');
                opener.focus();
            }
        });

        var onWide = function (query) { if (query.matches) { closeMore(); } };
        if (wide.addEventListener) {
            wide.addEventListener('change', onWide);
        }
    }

    // [data-print] düğmesi: sayfayı yazdırır (paket fişi).
    document.addEventListener('click', function (event) {
        if (event.target instanceof Element && event.target.closest('[data-print]')) {
            window.print();
        }
    });

    // [data-dirty-watch] formu: alan değişince "kaydedilmemiş değişiklik" gösterilir; kaydetmeden sayfadan çıkarken
    // tarayıcı uyarır. Gönderilen form uyarıdan çıkar.
    var dirty = new Set();
    document.querySelectorAll('form[data-dirty-watch]').forEach(function (form) {
        var mark = function () {
            dirty.add(form);
            form.classList.add('is-dirty');
        };
        form.addEventListener('input', mark);
        form.addEventListener('change', mark);
        form.addEventListener('submit', function () {
            // Bu form kaydediliyor; başka formda kaydedilmemiş değişiklik varsa tarayıcı yine uyarır (kaybolacak).
            dirty.delete(form);
        });
    });
    window.addEventListener('beforeunload', function (event) {
        if (dirty.size > 0) {
            event.preventDefault();
            event.returnValue = '';
        }
    });

    // Bölüm sekmeleri. Geniş ekranda: başlığı ekranın üst kısmını geçmiş son bölümün sekmesi vurgulanır (kaydırma).
    // Telefonda (en çok 900 px): gerçek sekme; aynı anda tek bölüm görünür, seçim adreste (#bolum) ve oturumda saklanır,
    // hata olan bölüm kendiliğinden açılır. JS yoksa hiçbir bölüm gizlenmez (gizleme sadece .is-tabbed ile).
    var tabs = document.querySelector('[data-section-tabs]');
    if (tabs) {
        var pairs = Array.prototype.slice.call(tabs.querySelectorAll('a[href^="#"]'))
            .map(function (link) { return { link: link, section: document.getElementById(link.getAttribute('href').slice(1)) }; })
            .filter(function (pair) { return pair.section; });
        var tabHost = tabs.parentElement;
        var narrow = window.matchMedia('(max-width: 900px)');
        var storeKey = 'cs-tab-' + (tabs.getAttribute('data-tab-key') || window.location.pathname);
        var editUrl = tabs.getAttribute('data-edit-url');
        var errorSection = tabs.getAttribute('data-error-section');

        var findPair = function (id) {
            return pairs.filter(function (pair) { return pair.section.id === id; })[0] || null;
        };
        var recall = function () {
            try { return window.sessionStorage.getItem(storeKey); } catch (e) { return null; }
        };
        var remember = function (id) {
            try { window.sessionStorage.setItem(storeKey, id); } catch (e) { /* saklanamazsa sorun değil */ }
        };
        var show = function (id) {
            var target = findPair(id) || pairs[0];
            pairs.forEach(function (pair) {
                var on = pair === target;
                pair.section.classList.toggle('is-active', on);
                pair.link.classList.toggle('is-current', on);
                if (on) { pair.link.setAttribute('aria-current', 'true'); } else { pair.link.removeAttribute('aria-current'); }
            });
            tabs.scrollLeft = Math.max(0, target.link.offsetLeft - (tabs.clientWidth - target.link.offsetWidth) / 2);
            remember(target.section.id);
            if (window.history && window.history.replaceState) {
                // Hata sayfası bir POST adresinde olabilir; yenilenebilsin diye düzenleme adresine #bölüm yazılır.
                window.history.replaceState(null, '', (editUrl || window.location.pathname + window.location.search) + '#' + target.section.id);
            }
        };
        var enterTabs = function () {
            var hash = window.location.hash.slice(1);
            var start = (errorSection && findPair(errorSection) && errorSection)
                || (findPair(hash) && hash)
                || (recall() && findPair(recall()) && recall())
                || pairs[0].section.id;
            tabHost.classList.add('is-tabbed');
            if (errorSection && findPair(errorSection)) { findPair(errorSection).link.classList.add('is-error'); }
            show(start);
            errorSection = null; // sadece ilk açılışta
        };
        var leaveTabs = function () {
            tabHost.classList.remove('is-tabbed');
            pairs.forEach(function (pair) { pair.section.classList.remove('is-active'); });
        };

        document.addEventListener('click', function (event) {
            if (!tabHost.classList.contains('is-tabbed') || !(event.target instanceof Element)) {
                return;
            }

            var link = event.target.closest('[data-section-tabs] a[href^="#"], a[data-tab-link]');
            var id = link ? link.getAttribute('href').slice(1) : '';
            if (!link || !findPair(id)) {
                return;
            }

            event.preventDefault();
            show(id);
            var top = tabs.getBoundingClientRect().top + window.pageYOffset - 130; // üstteki yapışkan menünün altı
            if (window.pageYOffset > top) {
                window.scrollTo(0, Math.max(0, top));
            }
        });
        window.addEventListener('hashchange', function () {
            var pair = findPair(window.location.hash.slice(1));
            if (pair && tabHost.classList.contains('is-tabbed')) { show(pair.section.id); }
        });

        var pending = false;
        var spy = function () {
            pending = false;
            if (tabHost.classList.contains('is-tabbed')) {
                return;
            }

            var line = window.innerHeight * 0.3;
            var current = pairs[0];
            pairs.forEach(function (pair) {
                if (pair.section.getBoundingClientRect().top <= line) { current = pair; }
            });
            pairs.forEach(function (pair) { pair.link.classList.toggle('is-current', pair === current); });
        };
        var schedule = function () {
            if (!pending) {
                pending = true;
                window.requestAnimationFrame(spy);
            }
        };
        window.addEventListener('scroll', schedule, { passive: true });
        document.addEventListener('scroll', schedule, { passive: true, capture: true });
        window.addEventListener('resize', schedule);

        var applyMode = function () {
            if (narrow.matches) { enterTabs(); } else { leaveTabs(); spy(); }
        };
        if (narrow.addEventListener) { narrow.addEventListener('change', applyMode); }
        applyMode();
    }

    // Renk paleti: "Başka renk" seçicisinden renk seçilince değer ilgili radyoya yazılır ve radyo seçilir
    // (form SwatchHex olarak bu radyonun değerini gönderir).
    document.addEventListener('input', function (event) {
        var color = event.target instanceof Element ? event.target.closest('[data-swatch-color]') : null;
        var picker = color ? color.closest('[data-swatch-picker]') : null;
        var radio = picker ? picker.querySelector('[data-swatch-custom]') : null;
        if (!color || !radio) {
            return;
        }

        radio.value = color.value.toUpperCase();
        radio.checked = true;
        radio.dispatchEvent(new Event('change', { bubbles: true }));
    });

    // Ülke listesi araması: [data-filter-input="#liste"] yazıldıkça listedeki [data-filter-item] satırları süzülür.
    document.addEventListener('input', function (event) {
        var input = event.target instanceof Element ? event.target.closest('[data-filter-input]') : null;
        var list = input ? document.querySelector(input.getAttribute('data-filter-input')) : null;
        if (!input || !list) {
            return;
        }

        var needle = input.value.trim().toLocaleLowerCase('tr');
        list.querySelectorAll('[data-filter-item]').forEach(function (item) {
            item.hidden = needle !== '' && (item.getAttribute('data-filter-item') || '').indexOf(needle) === -1;
        });
    });

    // Vitrin görseli formu: düğme hedefine göre sadece ilgili seçim (kategori ya da ürün) görünür. JS yoksa ikisi de görünür.
    var slideLink = document.querySelector('[data-slide-link]');
    if (slideLink) {
        var syncSlideTargets = function () {
            document.querySelectorAll('[data-slide-target]').forEach(function (field) {
                field.hidden = field.getAttribute('data-slide-target') !== slideLink.value;
            });
        };
        slideLink.addEventListener('change', syncSlideTargets);
        syncSlideTargets();
    }

    // Ürün ekleme sihirbazı: tek sayfa, tek form; adımlar tek tek gösterilir (JS yoksa hepsi alt alta durur).
    // İleri geçerken o adımın zorunlu alanları ([data-required]) denetlenir; sunucu yine doğrular.
    var wizard = document.querySelector('form[data-wizard]');
    if (wizard) {
        var wizardSteps = Array.prototype.slice.call(wizard.querySelectorAll('[data-wizard-step]'));
        var wizardCounter = wizard.querySelector('[data-wizard-counter]');
        var wizardDots = Array.prototype.slice.call(wizard.querySelectorAll('[data-wizard-dot]'));
        var wizardBusy = wizard.querySelector('[data-wizard-busy]');
        var wizardCurrent = 0;
        var wizardSubmitting = false;

        var wizardParse = function (text) {
            var value = String(text || '').trim().replace(/\s/g, '');
            if (!value) { return NaN; }
            // "1.250,50" ve "1,250.50" ikisi de: son ayraç ondalık sayılır.
            var comma = value.lastIndexOf(',');
            var dot = value.lastIndexOf('.');
            var decimal = comma > dot ? ',' : '.';
            var thousands = decimal === ',' ? /\./g : /,/g;
            return Number(value.replace(thousands, '').replace(decimal, '.'));
        };
        var wizardErrorBox = function (field) {
            var box = field.closest('.field');
            return box ? box.querySelector('[data-wizard-error]') : null;
        };
        var wizardSetError = function (field, message) {
            var box = wizardErrorBox(field);
            if (box) {
                box.textContent = message || '';
                box.hidden = !message;
            }
            field.classList.toggle('input-validation-error', !!message);
            field.setAttribute('aria-invalid', message ? 'true' : 'false');
        };
        // Adımdaki ilk geçersiz alanı döndürür (hata mesajlarını da yazar); hepsi geçerliyse null.
        var wizardValidate = function (index) {
            var firstBad = null;
            wizardSteps[index].querySelectorAll('[data-required]').forEach(function (field) {
                var message = '';
                if (!String(field.value || '').trim()) {
                    message = field.getAttribute('data-required');
                } else if (field.hasAttribute('data-positive-number') && !(wizardParse(field.value) > 0)) {
                    message = field.getAttribute('data-positive-number');
                }
                wizardSetError(field, message);
                if (message && !firstBad) { firstBad = field; }
            });
            return firstBad;
        };
        var wizardSummary = function () {
            var put = function (key, text) {
                var node = wizard.querySelector('[data-summary="' + key + '"]');
                if (node) { node.textContent = text; }
            };
            var input = wizard.querySelector('[data-photo-input]');
            var count = input && input.files ? input.files.length : 0;
            put('photos', count > 0 ? count + ' fotoğraf (ilki kapak)' : 'Fotoğraf eklemediniz: fotoğrafsız ürün satışa açılamaz, gizli kalır.');
            put('name', wizard.querySelector('#Name').value.trim());
            var category = wizard.querySelector('#CategoryId');
            put('category', category.selectedIndex >= 0 ? category.options[category.selectedIndex].text : '');
            put('description', wizard.querySelector('#Description').value.trim());
            var preview = wizard.querySelector('[data-usd-preview]');
            put('price', '$' + wizard.querySelector('#PriceUsd').value.trim() + (preview && preview.textContent ? ' ' + preview.textContent : ''));
        };
        var wizardShow = function (index, focusTitle) {
            wizardCurrent = Math.max(0, Math.min(wizardSteps.length - 1, index));
            wizardSteps.forEach(function (step, i) { step.hidden = i !== wizardCurrent; });
            wizardDots.forEach(function (dot, i) {
                dot.classList.toggle('is-done', i < wizardCurrent);
                dot.classList.toggle('is-current', i === wizardCurrent);
            });
            var title = wizardSteps[wizardCurrent].querySelector('.wizard__title');
            if (wizardCounter && title) {
                wizardCounter.textContent = 'Adım ' + (wizardCurrent + 1) + '/' + wizardSteps.length + ': ' + title.textContent.replace(/^\d+\.\s*/, '');
            }
            if (wizardCurrent === wizardSteps.length - 1) { wizardSummary(); }
            if (focusTitle && title) {
                title.focus();
                title.scrollIntoView({ block: 'start' });
            }
        };
        var wizardNext = function () {
            var bad = wizardValidate(wizardCurrent);
            if (bad) {
                bad.focus();
                return;
            }
            wizardShow(wizardCurrent + 1, true);
        };

        wizard.classList.add('is-wizard');
        wizard.querySelectorAll('[data-wizard-progress], [data-wizard-nav], [data-wizard-summary]').forEach(function (node) { node.hidden = false; });
        wizardShow(Math.max(0, (parseInt(wizard.getAttribute('data-error-step'), 10) || 1) - 1), false);

        wizard.addEventListener('click', function (event) {
            var target = event.target instanceof Element ? event.target : null;
            if (!target) { return; }
            if (target.closest('[data-wizard-next]')) {
                wizardNext();
            } else if (target.closest('[data-wizard-back]')) {
                wizardShow(wizardCurrent - 1, true);
            }
        });
        wizard.addEventListener('input', function (event) {
            if (event.target instanceof HTMLElement && event.target.hasAttribute('data-required')) {
                wizardSetError(event.target, '');
            }
        });
        // Enter yazı alanındayken formu göndermesin (satışa açmak için son adımdaki düğmeye basılmalı); "İleri" gibi davranır.
        wizard.addEventListener('keydown', function (event) {
            var target = event.target;
            if (event.key === 'Enter' && target instanceof HTMLInputElement && target.type !== 'file' && target.type !== 'submit') {
                event.preventDefault();
                if (wizardCurrent < wizardSteps.length - 1) { wizardNext(); }
            }
        });
        wizard.addEventListener('submit', function (event) {
            if (wizardSubmitting) {
                event.preventDefault();
                return;
            }
            for (var i = 0; i < wizardSteps.length - 1; i++) {
                var bad = wizardValidate(i);
                if (bad) {
                    event.preventDefault();
                    wizardShow(i, false);
                    bad.focus();
                    return;
                }
            }
            wizardSubmitting = true;
            if (wizardBusy) { wizardBusy.hidden = false; }
        });
        window.addEventListener('pageshow', function (event) {
            if (event.persisted) {
                wizardSubmitting = false;
                if (wizardBusy) { wizardBusy.hidden = true; }
            }
        });
    }

    // Hızlı ürün ekleme: seçilen fotoğrafların küçük önizlemesi. Büyük fotoğrafı doğrudan <img>'e vermek telefonu
    // yavaşlatır (ve CSP blob: göstermeye izin vermez); bu yüzden 160 px'lik küçük bir kare çizilip data: adresi olarak gösterilir.
    var photoInput = document.querySelector('[data-photo-input]');
    var photoList = document.querySelector('[data-photo-previews]');
    if (photoInput && photoList) {
        var photoRun = 0;
        var thumbnail = function (file) {
            if (!window.createImageBitmap) {
                return Promise.resolve(null);
            }

            return window.createImageBitmap(file).then(function (bitmap) {
                var size = 160;
                var side = Math.min(bitmap.width, bitmap.height);
                var canvas = document.createElement('canvas');
                canvas.width = size;
                canvas.height = size;
                canvas.getContext('2d').drawImage(bitmap, (bitmap.width - side) / 2, (bitmap.height - side) / 2, side, side, 0, 0, size, size);
                if (bitmap.close) { bitmap.close(); }
                return canvas.toDataURL('image/jpeg', 0.7);
            }).catch(function () { return null; }); // ör. HEIC: önizleme olmadan da yüklenir
        };

        photoInput.addEventListener('change', function () {
            var run = ++photoRun;
            var files = Array.prototype.slice.call(photoInput.files || []);
            photoList.textContent = '';

            var frames = files.map(function (file, index) {
                var item = document.createElement('li');
                item.className = 'photo-previews__item';
                var frame = document.createElement('span');
                frame.className = 'photo-previews__thumb';
                var name = document.createElement('span');
                name.className = 'photo-previews__name';
                name.textContent = (index === 0 ? 'Kapak · ' : '') + file.name;
                item.appendChild(frame);
                item.appendChild(name);
                photoList.appendChild(item);
                return frame;
            });

            // Sırayla: aynı anda onlarca büyük fotoğrafı çözmek telefonun belleğini zorlar.
            files.reduce(function (chain, file, index) {
                return chain.then(function () { return thumbnail(file); }).then(function (url) {
                    if (run !== photoRun) { return; }
                    if (url) {
                        var img = document.createElement('img');
                        img.alt = '';
                        img.width = 80;
                        img.height = 80;
                        img.src = url;
                        frames[index].appendChild(img);
                    } else {
                        frames[index].textContent = 'Önizleme yok';
                    }
                });
            }, Promise.resolve());
        });
    }
})();

// Dolar fiyatı yazılırken TL/euro karşılığını gösterir. Yuvarlama sunucudakiyle aynı (UsdPricing):
// TL 100 ve üstünde 10'un katına, altında tama; euro tama yukarı.
(function () {
    'use strict';

    function convert(usd, perUsd, isTry) {
        if (!usd) {
            return 0;
        }
        var raw = usd * perUsd;
        var step = isTry && raw >= 100 ? 10 : 1;
        return Math.ceil(raw / step - 1e-9) * step;
    }

    function parse(text) {
        var value = String(text || '').trim().replace(/\s/g, '');
        if (!value) {
            return NaN;
        }
        // "1.250,50" ve "1,250.50" ikisi de: son ayraç ondalık sayılır.
        var lastComma = value.lastIndexOf(',');
        var lastDot = value.lastIndexOf('.');
        var decimal = lastComma > lastDot ? ',' : '.';
        var thousands = decimal === ',' ? /\./g : /,/g;
        return Number(value.replace(thousands, '').replace(decimal, '.'));
    }

    function update(input) {
        var scope = input.closest('.field, td, tr, fieldset, form');
        var hint = scope ? scope.querySelector('[data-usd-preview]') : null;
        var rates = document.querySelector('[data-usd-rates]');
        if (!hint || !rates) {
            return;
        }
        var usd = parse(input.value);
        if (!(usd > 0)) {
            hint.textContent = '';
            return;
        }
        var nf = new Intl.NumberFormat('tr-TR', { maximumFractionDigits: 0 });
        hint.textContent = '≈ ₺' + nf.format(convert(usd, Number(rates.getAttribute('data-try')), true)) +
            ' · €' + nf.format(convert(usd, Number(rates.getAttribute('data-eur')), false));
    }

    document.addEventListener('input', function (event) {
        if (event.target instanceof HTMLInputElement && event.target.hasAttribute('data-usd-price')) {
            update(event.target);
        }
    });
    document.querySelectorAll('input[data-usd-price]').forEach(update);

    // Ücretsiz kargo anahtarı açılınca imleç boş tutar alanına gider.
    document.addEventListener('change', function (event) {
        if (event.target instanceof HTMLInputElement && event.target.hasAttribute('data-free-switch') && event.target.checked) {
            var amount = event.target.closest('.free-limit').querySelector('[data-usd-price]');
            if (!amount.value) {
                amount.focus();
            }
        }
    });
}());

// Bölge fiyat farkı: yazarken "50 dolarlık ürün … dolar görünür" örneği. Yuvarlama Market.Adjust ile aynı (fark varsa yukarı, tam dolara).
(function () {
    'use strict';
    document.addEventListener('input', function (event) {
        var input = event.target;
        if (!(input instanceof HTMLInputElement) || !input.hasAttribute('data-percent')) {
            return;
        }

        var preview = input.closest('.field').querySelector('[data-percent-preview]');
        var percent = input.value.trim() === '' ? 0 : Number(input.value.trim().replace(',', '.').replace('%', ''));
        preview.textContent = isNaN(percent) || percent < -50 || percent > 200
            ? 'Farkı -50 ile 200 arasında yazın.'
            : '50 dolarlık ürün ' + (percent === 0 ? 50 : Math.ceil(Math.round(50 * (100 + percent) * 100) / 10000)) + ' dolar görünür.';
    });
}());

// Ürün listesindeki yıldız ("Seçtiklerimiz"): sayfa yenilenmeden kaydeder; satır yerinde kalır, sayaç ve kısa bildirim güncellenir.
// İstek başarısız olursa (oturum kapanması, bağlantı) form normal gönderilir ve sunucu sonucu gösterir.
(function () {
    'use strict';
    var toast = document.querySelector('[data-feature-toast]');
    if (!toast || !window.fetch) {
        return;
    }

    var timer = 0;
    document.addEventListener('submit', function (event) {
        var form = event.target;
        if (!(form instanceof HTMLFormElement) || !form.hasAttribute('data-feature')) {
            return;
        }

        event.preventDefault();
        if (form.hasAttribute('data-busy')) {
            return;
        }

        form.setAttribute('data-busy', '');
        window.fetch(form.action, {
            method: 'POST',
            body: new FormData(form),
            credentials: 'same-origin',
            redirect: 'error',
            headers: { 'X-Requested-With': 'fetch' }
        }).then(function (response) {
            if (!response.ok) {
                throw new Error(String(response.status));
            }
            return response.json();
        }).then(function (result) {
            form.querySelector('button').setAttribute('aria-pressed', String(result.on));
            form.elements.namedItem('on').value = String(!result.on);
            document.querySelector('[data-feature-count]').textContent = result.count;
            toast.textContent = result.message;
            toast.classList.toggle('is-error', !result.ok);
            toast.classList.add('is-in');
            window.clearTimeout(timer);
            timer = window.setTimeout(function () { toast.classList.remove('is-in'); }, result.ok ? 2500 : 6000);
            form.removeAttribute('data-busy');
        }).catch(function () { form.submit(); });
    });
}());

// Palet dışı (özel) renk noktaları: renk #RRGGBB olarak data-swatch-color'da; CSP yüzünden style="" yazılmaz.
(function () {
    'use strict';
    document.querySelectorAll('[data-swatch-color]').forEach(function (dot) {
        var hex = dot.getAttribute('data-swatch-color');
        if (/^#[0-9a-f]{6}$/i.test(hex)) {
            dot.style.background = hex;
        }
    });
}());
