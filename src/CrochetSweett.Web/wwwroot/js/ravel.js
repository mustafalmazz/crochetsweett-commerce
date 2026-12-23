// 404 sayfasındaki örgü (Views/Shared/_Ravel.cshtml): ip çekildikçe örgü alttan yukarı, ilmek ilmek sökülür; yeterince çekilip
// bırakılınca ya da tıklanınca tamamı sökülür ve ana sayfaya gidilir. Az çekilip bırakılırsa örgü eski hâline döner.
(function () {
    'use strict';

    var link = document.querySelector('[data-ravel]');
    if (!link) {
        return;
    }

    var art = link.querySelector('svg');
    var thread = link.querySelector('[data-ravel-thread]');
    var ball = link.querySelector('[data-ravel-ball]');
    var grip = link.querySelector('[data-ravel-grip]');
    var still = window.matchMedia('(prefers-reduced-motion: reduce)');
    var FULL = 120;     // bu kadar çekilince (çizim birimi) örgünün tamamı sökülür
    var TRIGGER = 36;   // bu kadar çekilip bırakılırsa ana sayfaya gidilir
    var drag = null;
    var pull = 0;
    var frame = 0;
    var dragged = false;
    var leaving = false;

    // Sökülme sırası: en alt sıra sağdan sola, bir üstü soldan sağa...
    var order = [];
    Array.prototype.slice.call(link.querySelectorAll('[data-ravel-row]')).reverse().forEach(function (row, index) {
        var stitches = Array.prototype.slice.call(row.children);
        order = order.concat(index % 2 === 0 ? stitches.reverse() : stitches);
    });

    function draw(value) {
        pull = value;
        var gone = Math.round(Math.min(1, pull / FULL) * order.length);
        order.forEach(function (stitch, index) { stitch.classList.toggle('is-gone', index < gone); });
        ball.setAttribute('transform', 'translate(0 ' + pull.toFixed(1) + ')');
        thread.setAttribute('d', 'M200 8V' + (160 + pull).toFixed(1));
    }

    function glide(to, duration, done) {
        window.cancelAnimationFrame(frame);
        var from = pull;
        var start = 0;
        frame = window.requestAnimationFrame(function step(now) {
            start = start || now;
            var t = Math.min(1, (now - start) / duration);
            draw(from + (to - from) * (1 - Math.pow(1 - t, 2)));
            if (t < 1) {
                frame = window.requestAnimationFrame(step);
            } else if (done) {
                done();
            }
        });
    }

    function leave() {
        if (leaving) {
            return;
        }
        leaving = true;
        link.classList.add('is-pulled');
        glide(FULL, 200 + 650 * (1 - Math.min(1, pull / FULL)), function () { window.location.assign(link.href); });
    }

    grip.addEventListener('pointerdown', function (event) {
        dragged = false;
        if (leaving || event.button !== 0 || still.matches) {
            return;
        }
        window.cancelAnimationFrame(frame);
        drag = { id: event.pointerId, y: event.clientY, scale: 252 / art.getBoundingClientRect().width };
    });

    window.addEventListener('pointermove', function (event) {
        if (!drag || event.pointerId !== drag.id) {
            return;
        }
        var distance = Math.max(0, (event.clientY - drag.y) * drag.scale);
        if (distance > 4) {
            dragged = true;
            link.classList.add('is-pulled');
        }
        draw(Math.min(FULL, distance));
    });

    function release(event) {
        if (!drag || event.pointerId !== drag.id) {
            return;
        }
        drag = null;
        if (dragged && pull >= TRIGGER && event.type === 'pointerup') {
            leave();
        } else if (dragged) {
            link.classList.remove('is-pulled');
            glide(0, 280);
        }
    }
    window.addEventListener('pointerup', release);
    window.addEventListener('pointercancel', release);

    link.addEventListener('dragstart', function (event) { event.preventDefault(); });
    link.addEventListener('click', function (event) {
        if (dragged) {
            dragged = false;
            event.preventDefault();
            return;
        }
        // Yeni sekmede açma ve hareketi azaltma: sıradan bağlantı.
        if (still.matches || event.ctrlKey || event.metaKey || event.shiftKey || event.altKey) {
            return;
        }
        event.preventDefault();
        leave();
    });

    // Geri tuşuyla dönülünce örgü yeniden bütün olsun.
    window.addEventListener('pageshow', function (event) {
        if (event.persisted) {
            leaving = false;
            link.classList.remove('is-pulled');
            draw(0);
        }
    });
}());
