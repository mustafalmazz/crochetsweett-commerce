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

    // Bölüm sekmeleri: başlığı ekranın üst kısmını geçmiş son bölümün sekmesi vurgulanır.
    var tabs = document.querySelector('[data-section-tabs]');
    if (tabs) {
        var pairs = Array.prototype.slice.call(tabs.querySelectorAll('a[href^="#"]'))
            .map(function (link) { return { link: link, section: document.getElementById(link.getAttribute('href').slice(1)) }; })
            .filter(function (pair) { return pair.section; });
        var pending = false;
        var spy = function () {
            pending = false;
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
        spy();
    }
})();
