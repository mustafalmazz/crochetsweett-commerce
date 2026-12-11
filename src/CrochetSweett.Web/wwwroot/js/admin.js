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
})();
