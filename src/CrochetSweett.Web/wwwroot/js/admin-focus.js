// Odak noktası seçici (_FocusPicker.cshtml). Değerler yüzde (0–100) olarak gizli alanlara yazılır.
// CSP: stil yalnızca JS'den (element.style) verilir; markup'ta style="" yok.
(function () {
    'use strict';

    function clamp(v) { return Math.max(0, Math.min(100, Math.round(v))); }

    function init(picker) {
        var xInput = picker.querySelector('[data-focus-x]');
        var yInput = picker.querySelector('[data-focus-y]');
        var stage = picker.querySelector('[data-focus-stage]');
        var image = picker.querySelector('[data-focus-image]');
        var dot = picker.querySelector('[data-focus-dot]');
        var previews = picker.querySelectorAll('[data-focus-preview]');
        var noPreview = picker.querySelector('[data-focus-nopreview]');
        var dragging = false;

        function show(x, y, silent) {
            xInput.value = String(x);
            yInput.value = String(y);
            dot.style.left = x + '%';
            dot.style.top = y + '%';
            previews.forEach(function (p) { p.style.objectPosition = x + '% ' + y + '%'; });
            if (!silent) {
                xInput.dispatchEvent(new Event('input', { bubbles: true })); // kaydedilmemiş değişiklik uyarısı
            }
        }

        function fromPointer(event) {
            var box = image.getBoundingClientRect();
            if (box.width === 0 || box.height === 0) { return; }
            show(clamp(((event.clientX - box.left) / box.width) * 100), clamp(((event.clientY - box.top) / box.height) * 100));
        }

        stage.addEventListener('pointerdown', function (event) {
            dragging = true;
            stage.setPointerCapture(event.pointerId);
            fromPointer(event);
            event.preventDefault();
        });
        stage.addEventListener('pointermove', function (event) { if (dragging) { fromPointer(event); } });
        stage.addEventListener('pointerup', function () { dragging = false; });
        stage.addEventListener('pointercancel', function () { dragging = false; });
        stage.addEventListener('keydown', function (event) {
            var step = { ArrowLeft: [-5, 0], ArrowRight: [5, 0], ArrowUp: [0, -5], ArrowDown: [0, 5] }[event.key];
            if (!step) { return; }
            event.preventDefault();
            show(clamp(Number(xInput.value) + step[0]), clamp(Number(yInput.value) + step[1]));
        });

        function setSource(src) {
            image.src = src;
            previews.forEach(function (p) { p.src = src; });
        }

        image.addEventListener('error', function () {
            if (image.getAttribute('src')) {
                stage.hidden = true;
                noPreview.hidden = false;
            }
        });
        image.addEventListener('load', function () {
            stage.hidden = false;
            noPreview.hidden = true;
        });

        var form = picker.closest('form');
        var file = form ? form.querySelector('[data-focus-file]') : null;
        if (file) {
            file.addEventListener('change', function () {
                var chosen = file.files && file.files[0];
                if (!chosen) { return; }
                var reader = new FileReader();
                reader.onload = function () {
                    picker.hidden = false;
                    setSource(String(reader.result));
                    show(50, 50);
                };
                reader.readAsDataURL(chosen); // data: img-src'de izinli (blob: değil)
            });
        }

        show(clamp(Number(xInput.value || 50)), clamp(Number(yInput.value || 50)), true);
    }

    document.querySelectorAll('[data-focus-picker]').forEach(init);
}());
