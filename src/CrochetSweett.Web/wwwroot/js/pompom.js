// Ana sayfadaki sarkan ip ve ponpon (Views/Home/_Pompom.cshtml).
// Küçük bir yay benzetimi: ponpon çekilince ip esner, bırakınca yaylanıp durur. Durunca çizim döngüsü de durur (pil).
// Sadece ponponun üstünde dokunma yakalanır; sayfayı kaydırma etkilenmez. Hareketi azaltmayı seçen kullanıcıda ponpon
// yaylanmadan yerinde durur ama dokununca ürün yine çıkar.
(function () {
    'use strict';

    var root = document.querySelector('[data-pompom]');
    if (!root) {
        return;
    }

    var ball = root.querySelector('[data-pompom-ball]');
    var strand = root.querySelector('[data-pompom-strand]');
    var twist = root.querySelector('[data-pompom-twist]');
    var hint = root.querySelector('[data-pompom-hint]');
    var card = root.querySelector('[data-pompom-card]');
    var live = root.querySelector('[data-pompom-live]');
    var items = Array.prototype.slice.call(root.querySelectorAll('[data-pompom-item]'));
    if (!ball || !card || items.length === 0) {
        return;
    }

    var still = window.matchMedia('(prefers-reduced-motion: reduce)');
    var RADIUS = 24;        // ponponun yarıçapı (CSS: 54 px düğme, görünen yün ~48 px)
    var MAX_PULL = 130;     // ip en fazla bu kadar esner
    var TRIGGER = 38;       // bu kadar çekilip bırakılırsa ürün çıkar
    var rest = 0;           // ipin dinlenme boyu (CSS'teki --pompom-length)
    var x = 0, y = 0, vx = 0, vy = 0;
    var frame = 0, last = 0;
    var drag = null;
    var moved = false;
    var current = -1;
    var hintText = hint.textContent;

    root.hidden = false;
    measure();

    function measure() {
        rest = parseFloat(getComputedStyle(root).getPropertyValue('--pompom-length')) || 90;
    }

    function draw() {
        var top = y - RADIUS + 4;
        var slack = Math.max(0, rest - Math.hypot(x, y));
        // Orta nokta: gevşekken yana bollaşır, hareket ederken hafif geride kalır.
        var cx = x * 0.5 - Math.max(-18, Math.min(18, vx * 0.03)) + slack * 0.35;
        var cy = top * 0.55 + slack * 0.25;
        var path = 'M0 -6Q' + cx.toFixed(1) + ' ' + cy.toFixed(1) + ' ' + x.toFixed(1) + ' ' + top.toFixed(1);
        strand.setAttribute('d', path);
        twist.setAttribute('d', path);
        var angle = Math.atan2(-x, Math.max(y, 30)) * 57.3;
        ball.style.transform = 'translate(' + x.toFixed(1) + 'px,' + y.toFixed(1) + 'px) rotate(' + angle.toFixed(1) + 'deg)';
    }

    function step(now) {
        var elapsed = Math.min(0.034, (now - last) / 1000 || 0.016);
        last = now;
        // İki alt adım: hızlı harekette de kararlı.
        for (var i = 0; i < 2; i++) {
            var dt = elapsed / 2;
            if (!drag) {
                vx += (-55 * x - 2.4 * vx) * dt;
                vy += (-190 * (y - rest) - 7.5 * vy) * dt;
                x += vx * dt;
                y += vy * dt;
            }
        }
        draw();
        if (!drag && Math.abs(vx) + Math.abs(vy) < 3 && Math.abs(x) + Math.abs(y - rest) < 0.6) {
            settle();
            return;
        }
        frame = window.requestAnimationFrame(step);
    }

    function settle() {
        x = 0; y = rest; vx = 0; vy = 0; frame = 0;
        draw();
    }

    function wake() {
        if (still.matches) {
            if (!drag) { settle(); } else { draw(); }
            return;
        }
        if (!frame) {
            last = performance.now();
            frame = window.requestAnimationFrame(step);
        }
    }

    // ---- Ürün kartı

    function pick() {
        if (items.length === 1) {
            return 0;
        }
        var next = Math.floor(Math.random() * (items.length - 1));
        return next >= current && current !== -1 ? next + 1 : next;
    }

    function reveal() {
        current = pick();
        items.forEach(function (item, i) { item.hidden = i !== current; });
        card.hidden = false;
        card.classList.remove('is-in');
        void card.offsetWidth; // tekrar çekince kart yeniden sallanarak insin
        card.classList.add('is-in');
        ball.setAttribute('aria-expanded', 'true');
        hint.classList.add('is-used');
        live.textContent = root.querySelector('.pompom-card__title').textContent + ': '
            + items[current].querySelector('strong').textContent;
        if (navigator.vibrate && !still.matches && navigator.userActivation && navigator.userActivation.hasBeenActive) {
            navigator.vibrate(12);
        }
    }

    function close(returnFocus) {
        if (card.hidden) {
            return;
        }
        var inside = card.contains(document.activeElement);
        card.hidden = true;
        ball.setAttribute('aria-expanded', 'false');
        live.textContent = '';
        if (returnFocus && inside) {
            ball.focus();
        }
    }

    root.querySelector('[data-pompom-close]').addEventListener('click', function () { close(true); });
    document.addEventListener('keydown', function (event) {
        if (event.key === 'Escape') { close(true); }
    });
    document.addEventListener('pointerdown', function (event) {
        if (!(event.target instanceof Node) || !root.contains(event.target)) { close(false); }
    });

    // ---- Çekme

    function setReady(ready) {
        root.classList.toggle('is-ready', ready);
        hint.textContent = ready ? hint.getAttribute('data-release') : hintText;
    }

    ball.addEventListener('pointerdown', function (event) {
        if (event.button !== 0) {
            return;
        }
        drag = { id: event.pointerId, startX: event.clientX - x, startY: event.clientY - (y - rest), pull: 0 };
        moved = false;
        try { ball.setPointerCapture(event.pointerId); } catch { /* yakalanamazsa pencere dinleyicileri yeter */ }
        root.classList.add('is-dragging');
        wake();
    });

    // Hareket ve bırakma pencerede dinlenir: ponpon parmağın gerisinde kalır, imleç üstünden çıksa da çekme sürer.
    window.addEventListener('pointermove', function (event) {
        if (!drag || event.pointerId !== drag.id) {
            return;
        }
        var dx = event.clientX - drag.startX;
        var dy = event.clientY - drag.startY;
        var distance = Math.hypot(dx, dy);
        if (distance > 6) {
            moved = true;
        }
        // Lastik etkisi: çektikçe zorlaşır, MAX_PULL'u geçmez; yukarı itince ip sadece gevşer.
        var pulled = MAX_PULL * (1 - Math.exp(-distance / MAX_PULL));
        var ratio = distance > 0 ? pulled / distance : 0;
        x = dx * ratio;
        y = Math.max(RADIUS, rest + dy * ratio);
        drag.pull = Math.hypot(x, y) - rest; // ipin esnemesi: yana çekmek de sayılır
        vx = 0; vy = 0;
        setReady(drag.pull >= TRIGGER);
        wake();
    });

    function release(event, cancelled) {
        if (!drag || event.pointerId !== drag.id) {
            return;
        }
        var enough = !cancelled && drag.pull >= TRIGGER;
        drag = null;
        root.classList.remove('is-dragging');
        setReady(false);
        wake();
        if (enough) {
            reveal();
        }
    }

    window.addEventListener('pointerup', function (event) { release(event, false); });
    window.addEventListener('pointercancel', function (event) { release(event, true); });

    // Dokunma ve klavye (Enter/boşluk): ip kendi kendine çekilir, ürün çıkar. Sürükleme sonrası gelen tıklama sayılmaz.
    ball.addEventListener('click', function (event) {
        if (moved && event.detail !== 0) {
            moved = false;
            return;
        }
        if (still.matches) {
            reveal();
            return;
        }
        vy += 820;
        vx += 60;
        wake();
        window.setTimeout(reveal, 180);
    });

    // ---- Canlılık: ilk açılışta yukarıdan sarkar, sayfa kayınca hafifçe sallanır.

    var scrollY = window.scrollY;
    window.addEventListener('scroll', function () {
        var delta = window.scrollY - scrollY;
        scrollY = window.scrollY;
        if (drag || still.matches || scrollY > 600) {
            return;
        }
        vy = Math.max(-260, Math.min(260, vy - delta * 5));
        vx = Math.max(-90, Math.min(90, vx + delta * 1.2));
        wake();
    }, { passive: true });

    window.addEventListener('resize', function () { measure(); wake(); });

    if (still.matches) {
        settle();
        root.classList.add('is-down');
    } else {
        y = -RADIUS;
        draw();
        window.setTimeout(function () {
            vx = 70;
            wake();
            root.classList.add('is-down');
        }, 450);
    }
})();
