// Ürün fotoğraflarını sürükle-bırak ile sıralama (fare ve dokunma, Pointer Events).
// Sadece köşedeki tutamaktan tutulur; böylece telefonda sayfa kaydırma bozulmaz.
// Kart sürüklenirken diğerleri yer değiştirir; bırakınca sıra değiştiyse gizli formla gönderilir (ilk fotoğraf kapak).
// JS yoksa oklar ve "Kapak yap" düğmeleri aynı işi yapar.
(function () {
    'use strict';

    var grid = document.querySelector('[data-image-sort]');
    var form = document.querySelector('[data-image-sort-form]');
    if (!grid || !form) { return; }

    function cards() {
        return Array.prototype.filter.call(grid.children, function (c) { return c.hasAttribute('data-image-id'); });
    }

    function order() {
        return cards().map(function (c) { return c.getAttribute('data-image-id'); });
    }

    var initial = order().join(',');
    var drag = null;
    var scrollSpeed = 0;
    var scrolling = false;

    // Telefonda kartlar alt alta: parmak ekranın kenarına gelince sayfa kendiliğinden kayar.
    function autoScroll() {
        if (!drag || scrollSpeed === 0) { scrolling = false; return; }
        window.scrollBy(0, scrollSpeed);
        moveTo(drag.x, drag.y);
        window.requestAnimationFrame(autoScroll);
    }

    function moveTo(x, y) {
        var under = document.elementFromPoint(x, y);
        var target = under && under.closest('[data-image-id]');
        if (!target || target === drag.card || target.parentElement !== grid) { return; }
        var list = cards();
        var from = list.indexOf(drag.card);
        var to = list.indexOf(target);
        grid.insertBefore(drag.card, from < to ? target.nextSibling : target);
    }

    function finish(save) {
        if (!drag) { return; }
        drag.card.classList.remove('is-dragging');
        grid.classList.remove('is-sorting');
        drag = null;
        scrollSpeed = 0;
        var now = order();
        if (!save || now.join(',') === initial) { return; }

        form.querySelectorAll('input[name="order"]').forEach(function (i) { i.remove(); });
        now.forEach(function (id) {
            var input = document.createElement('input');
            input.type = 'hidden';
            input.name = 'order';
            input.value = id;
            form.appendChild(input);
        });
        grid.classList.add('is-saving');
        if (form.requestSubmit) { form.requestSubmit(); } else { form.submit(); }
    }

    grid.addEventListener('pointerdown', function (e) {
        var handle = e.target.closest('[data-drag-handle]');
        if (!handle || drag || (e.pointerType === 'mouse' && e.button !== 0)) { return; }
        e.preventDefault();
        handle.setPointerCapture(e.pointerId);
        drag = { card: handle.closest('[data-image-id]'), pointer: e.pointerId, x: e.clientX, y: e.clientY };
        drag.card.classList.add('is-dragging');
        grid.classList.add('is-sorting');
    });

    grid.addEventListener('pointermove', function (e) {
        if (!drag || e.pointerId !== drag.pointer) { return; }
        drag.x = e.clientX;
        drag.y = e.clientY;
        moveTo(e.clientX, e.clientY);
        var edge = 72;
        scrollSpeed = e.clientY < edge ? -10 : (e.clientY > window.innerHeight - edge ? 10 : 0);
        if (scrollSpeed !== 0 && !scrolling) {
            scrolling = true;
            window.requestAnimationFrame(autoScroll);
        }
    });

    grid.addEventListener('pointerup', function (e) {
        if (drag && e.pointerId === drag.pointer) { finish(true); }
    });

    grid.addEventListener('pointercancel', function (e) {
        if (drag && e.pointerId === drag.pointer) { finish(true); }
    });

    // Tutamak bir düğme: klavyeyle Enter/Boşluk bir şey yapmaz, sıralama için oklar var.
    grid.addEventListener('click', function (e) {
        if (e.target.closest('[data-drag-handle]')) { e.preventDefault(); }
    });
}());
